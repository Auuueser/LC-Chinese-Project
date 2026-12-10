using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace V81TestChn;

/// <summary>
/// Self-contained pure-C# BZip2 + POSIX/USTAR/GNU/PAX TAR extractor with strict allowlist
/// filtering, path traversal protection, reparse-point checks, and CRC32 verification.
/// Zero external NuGet/native/subprocess dependencies (netstandard2.1 compatible).
/// </summary>
internal static class UpstreamArchiveExtractor
{
    private const int TarBlockSize = 512;
    private const int IoBufferSize = 65536;
    private const int MaxTarEntryCount = 65536;
    private const int MaxLongLinkBytes = 65536;
    private const int MaxPaxHeaderBytes = 262144;
    private const long MinDecompressedStreamSafetyCap = 2L * 1024L * 1024L * 1024L;
    private const float ProgressReportStep = 0.01f;

    private static readonly StringComparison PathComparison =
        Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    private static readonly StringComparer PathComparer =
        Path.DirectorySeparatorChar == '\\'
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    internal static void ExtractAllowlistedTarBz2(
        string archivePath,
        string targetDir,
        IReadOnlyDictionary<string, string> entryMap,
        long maxTotalBytes,
        CancellationToken token = default,
        Action<float>? onProgress = null)
    {
        if (string.IsNullOrWhiteSpace(archivePath))
            throw new ArgumentException("Archive path is required.", nameof(archivePath));
        if (string.IsNullOrWhiteSpace(targetDir))
            throw new ArgumentException("Target directory is required.", nameof(targetDir));
        if (entryMap == null || entryMap.Count == 0)
            throw new ArgumentException("Allowlist entry map must not be empty.", nameof(entryMap));
        if (maxTotalBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxTotalBytes), "Maximum byte limit must be positive.");

        var targetRoot = NormalizeDirectoryRoot(Path.GetFullPath(targetDir));
        var targetRootWithSep = targetRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
            ? targetRoot
            : targetRoot + Path.DirectorySeparatorChar;

        var normalizedAllowlist = BuildValidatedAllowlist(entryMap, targetRoot, targetRootWithSep, out var requiredKeysByDest);
        var extractedDestinations = new HashSet<string>(PathComparer);

        Directory.CreateDirectory(targetRoot);
        EnsureNotReparsePoint(targetRoot, "Target directory");

        long maxDecompressedStreamBytes = maxTotalBytes <= long.MaxValue / 8
            ? Math.Max(maxTotalBytes * 8L, MinDecompressedStreamSafetyCap)
            : long.MaxValue;

        using var fileStream = new FileStream(
            archivePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            IoBufferSize);

        long compressedLength = fileStream.Length;
        if (compressedLength <= 0)
            throw new InvalidDataException("Archive file is empty.");

        float lastReportedProgress = -1f;
        void ReportProgress(bool force)
        {
            if (onProgress == null) return;
            float progress = compressedLength > 0
                ? (float)((double)fileStream.Position / compressedLength)
                : 0f;
            if (progress < 0f) progress = 0f;
            else if (progress > 1f) progress = 1f;

            if (force || lastReportedProgress < 0f || progress - lastReportedProgress >= ProgressReportStep)
            {
                lastReportedProgress = progress;
                onProgress(progress);
            }
        }

        ReportProgress(force: true);

        using var bz2Stream = new BZip2ReadStream(fileStream, leaveOpen: true, token);
        var headerBuf = new byte[TarBlockSize];
        var scratchBuf = new byte[IoBufferSize];

        long totalWrittenBytes = 0L;
        long totalDecompressedBytes = 0L;
        int entryCount = 0;
        int consecutiveZeroBlocks = 0;

        string? nextGnuLongName = null;
        string? nextPaxPath = null;
        long? nextPaxSize = null;
        string? globalPaxPath = null;
        long? globalPaxSize = null;

        while (true)
        {
            token.ThrowIfCancellationRequested();

            int headerRead = ReadFullBlock(bz2Stream, headerBuf, TarBlockSize, token);
            if (headerRead == 0)
            {
                break;
            }
            if (headerRead < TarBlockSize)
            {
                throw new InvalidDataException("Truncated TAR header block.");
            }

            AddDecompressedBytes(ref totalDecompressedBytes, TarBlockSize, maxDecompressedStreamBytes);
            ReportProgress(force: false);

            if (IsAllZero(headerBuf))
            {
                consecutiveZeroBlocks++;
                if (consecutiveZeroBlocks >= 2)
                {
                    break;
                }
                continue;
            }

            consecutiveZeroBlocks = 0;
            entryCount++;
            if (entryCount > MaxTarEntryCount)
            {
                throw new InvalidDataException($"TAR archive exceeded maximum entry limit ({MaxTarEntryCount}).");
            }

            VerifyTarHeaderChecksum(headerBuf);

            byte typeFlag = headerBuf[156];
            long headerSize = ParseTarSize(headerBuf);
            long effectiveSize = nextPaxSize ?? globalPaxSize ?? headerSize;
            if (effectiveSize < 0)
            {
                throw new InvalidDataException("TAR entry has a negative size.");
            }

            long paddingBytes = (TarBlockSize - (effectiveSize % TarBlockSize)) % TarBlockSize;

            if (typeFlag == (byte)'L')
            {
                if (headerSize > MaxLongLinkBytes)
                    throw new InvalidDataException("GNU LongLink path exceeds maximum allowed length.");
                var nameBytes = ReadExactBytes(bz2Stream, (int)headerSize, token, ref totalDecompressedBytes, maxDecompressedStreamBytes);
                DrainExact(bz2Stream, (TarBlockSize - (headerSize % TarBlockSize)) % TarBlockSize, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                nextGnuLongName = DecodeUtf8TrimNulls(nameBytes);
                continue;
            }

            if (typeFlag == (byte)'K')
            {
                DrainExact(bz2Stream, headerSize + ((TarBlockSize - (headerSize % TarBlockSize)) % TarBlockSize), scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                continue;
            }

            if (typeFlag == (byte)'x' || typeFlag == (byte)'g')
            {
                if (headerSize > MaxPaxHeaderBytes)
                    throw new InvalidDataException("PAX extended header exceeds maximum allowed length.");
                var paxBytes = ReadExactBytes(bz2Stream, (int)headerSize, token, ref totalDecompressedBytes, maxDecompressedStreamBytes);
                DrainExact(bz2Stream, (TarBlockSize - (headerSize % TarBlockSize)) % TarBlockSize, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                ParsePaxHeader(paxBytes, out var parsedPath, out var parsedSize);
                if (typeFlag == (byte)'x')
                {
                    if (parsedPath != null) nextPaxPath = parsedPath;
                    if (parsedSize.HasValue) nextPaxSize = parsedSize;
                }
                else
                {
                    if (parsedPath != null) globalPaxPath = parsedPath;
                    if (parsedSize.HasValue) globalPaxSize = parsedSize;
                }
                continue;
            }

            string rawEntryPath = nextPaxPath
                ?? nextGnuLongName
                ?? globalPaxPath
                ?? ExtractHeaderPath(headerBuf);

            nextGnuLongName = null;
            nextPaxPath = null;
            nextPaxSize = null;

            bool isRegularFile = typeFlag == 0 || typeFlag == (byte)'0';
            bool isLink = typeFlag == (byte)'1' || typeFlag == (byte)'2';
            bool isDirectory = typeFlag == (byte)'5';

            if (isDirectory)
            {
                if (effectiveSize > 0 || paddingBytes > 0)
                {
                    DrainExact(bz2Stream, effectiveSize + paddingBytes, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                }
                continue;
            }

            if (isLink)
            {
                if (MatchesAllowlistEvenIfUnsafe(rawEntryPath, normalizedAllowlist))
                {
                    throw new InvalidDataException($"Archive contains disallowed link targeting allowlisted entry '{rawEntryPath}'.");
                }
                if (effectiveSize > 0 || paddingBytes > 0)
                {
                    DrainExact(bz2Stream, effectiveSize + paddingBytes, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                }
                continue;
            }

            if (!isRegularFile)
            {
                if (MatchesAllowlistEvenIfUnsafe(rawEntryPath, normalizedAllowlist))
                {
                    throw new InvalidDataException($"Archive contains non-regular entry (type 0x{typeFlag:X2}) targeting allowlisted entry '{rawEntryPath}'.");
                }
                if (effectiveSize > 0 || paddingBytes > 0)
                {
                    DrainExact(bz2Stream, effectiveSize + paddingBytes, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                }
                continue;
            }

            if (!TryMatchSafeRegularFile(rawEntryPath, normalizedAllowlist, out var destSpec))
            {
                if (effectiveSize > 0 || paddingBytes > 0)
                {
                    DrainExact(bz2Stream, effectiveSize + paddingBytes, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
                }
                continue;
            }

            if (!extractedDestinations.Add(destSpec.FullPath))
            {
                throw new InvalidDataException($"Archive contains duplicate entry for destination '{destSpec.RelativePath}'.");
            }

            if (effectiveSize > maxTotalBytes - totalWrittenBytes)
            {
                throw new InvalidDataException($"Archive extraction exceeds maximum allowed output size ({maxTotalBytes} bytes).");
            }

            EnsureSafeParentDirectoryChain(targetRoot, destSpec.Segments);
            if (File.Exists(destSpec.FullPath))
            {
                EnsureNotReparsePoint(destSpec.FullPath, "Destination file");
            }

            using (var outputStream = new FileStream(
                destSpec.FullPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                IoBufferSize))
            {
                long remaining = effectiveSize;
                while (remaining > 0)
                {
                    token.ThrowIfCancellationRequested();
                    int toRead = (int)Math.Min(scratchBuf.Length, remaining);
                    int n = bz2Stream.Read(scratchBuf, 0, toRead);
                    if (n == 0)
                    {
                        throw new InvalidDataException($"Truncated TAR entry payload for '{rawEntryPath}'.");
                    }

                    AddDecompressedBytes(ref totalDecompressedBytes, n, maxDecompressedStreamBytes);
                    totalWrittenBytes += n;
                    if (totalWrittenBytes > maxTotalBytes)
                    {
                        throw new InvalidDataException($"Archive extraction exceeds maximum allowed output size ({maxTotalBytes} bytes).");
                    }

                    outputStream.Write(scratchBuf, 0, n);
                    remaining -= n;
                    ReportProgress(force: false);
                }
            }

            if (paddingBytes > 0)
            {
                DrainExact(bz2Stream, paddingBytes, scratchBuf, token, ref totalDecompressedBytes, maxDecompressedStreamBytes, () => ReportProgress(false));
            }
        }

        // Drain the rest of the BZip2 stream so the final block CRC32 and combined stream CRC32
        // are always verified even when TAR end-of-archive markers appear mid-block.
        while (true)
        {
            token.ThrowIfCancellationRequested();
            int n = bz2Stream.Read(scratchBuf, 0, scratchBuf.Length);
            if (n == 0)
            {
                break;
            }
            AddDecompressedBytes(ref totalDecompressedBytes, n, maxDecompressedStreamBytes);
            ReportProgress(force: false);
        }

        foreach (var pair in requiredKeysByDest)
        {
            if (!extractedDestinations.Contains(pair.Key))
            {
                throw new InvalidDataException($"Required archive entry '{pair.Value}' was not found in '{Path.GetFileName(archivePath)}'.");
            }
        }

        onProgress?.Invoke(1f);
    }

    private readonly struct DestinationSpec
    {
        public DestinationSpec(string relativePath, string fullPath, string[] segments)
        {
            RelativePath = relativePath;
            FullPath = fullPath;
            Segments = segments;
        }

        public string RelativePath { get; }
        public string FullPath { get; }
        public string[] Segments { get; }
    }

    private static Dictionary<string, DestinationSpec> BuildValidatedAllowlist(
        IReadOnlyDictionary<string, string> entryMap,
        string targetRoot,
        string targetRootWithSep,
        out Dictionary<string, string> requiredKeysByDest)
    {
        var allowlist = new Dictionary<string, DestinationSpec>(StringComparer.OrdinalIgnoreCase);
        requiredKeysByDest = new Dictionary<string, string>(PathComparer);

        foreach (var kvp in entryMap)
        {
            string normalizedKey = ValidateAndNormalizeAllowlistKey(kvp.Key);
            DestinationSpec destSpec = ValidateAndResolveDestination(targetRoot, targetRootWithSep, kvp.Value);

            if (allowlist.ContainsKey(normalizedKey))
            {
                throw new ArgumentException($"Duplicate normalized allowlist key '{normalizedKey}'.", nameof(entryMap));
            }

            if (requiredKeysByDest.ContainsKey(destSpec.FullPath))
            {
                throw new ArgumentException($"Duplicate destination path '{destSpec.RelativePath}' in allowlist.", nameof(entryMap));
            }

            allowlist[normalizedKey] = destSpec;
            requiredKeysByDest[destSpec.FullPath] = kvp.Key;
        }

        return allowlist;
    }

    private static string ValidateAndNormalizeAllowlistKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Allowlist key must not be empty.");
        if (key.IndexOf('\0') >= 0 || key.IndexOf(':') >= 0)
            throw new ArgumentException($"Allowlist key '{key}' contains invalid characters.");

        string normalized = key.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal))
            throw new ArgumentException($"Allowlist key '{key}' must be relative.");

        var rawSegments = normalized.Split('/');
        var cleanSegments = new List<string>(rawSegments.Length);
        for (int i = 0; i < rawSegments.Length; i++)
        {
            string seg = rawSegments[i];
            if (seg.Length == 0 || seg == ".")
                continue;
            if (seg == "..")
                throw new ArgumentException($"Allowlist key '{key}' must not contain parent traversal.");
            cleanSegments.Add(seg);
        }

        if (cleanSegments.Count == 0)
            throw new ArgumentException($"Allowlist key '{key}' resolves to an empty path.");

        return string.Join("/", cleanSegments);
    }

    private static DestinationSpec ValidateAndResolveDestination(
        string targetRoot,
        string targetRootWithSep,
        string destinationRelativePath)
    {
        if (string.IsNullOrWhiteSpace(destinationRelativePath))
            throw new ArgumentException("Destination path must not be empty.");
        if (destinationRelativePath.IndexOf('\0') >= 0 || destinationRelativePath.IndexOf(':') >= 0)
            throw new ArgumentException($"Destination path '{destinationRelativePath}' contains invalid characters.");
        if (Path.IsPathRooted(destinationRelativePath))
            throw new ArgumentException($"Destination path '{destinationRelativePath}' must be relative.");

        string normalized = destinationRelativePath.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.EndsWith("/", StringComparison.Ordinal))
            throw new ArgumentException($"Destination path '{destinationRelativePath}' must not start or end with a slash.");

        var segments = normalized.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            string seg = segments[i];
            if (seg.Length == 0 || seg == "." || seg == "..")
                throw new ArgumentException($"Destination path '{destinationRelativePath}' contains an invalid segment.");
            if (seg.IndexOfAny(InvalidFileNameChars) >= 0)
                throw new ArgumentException($"Destination path '{destinationRelativePath}' contains invalid filename characters.");
        }

        string combined = targetRoot;
        for (int i = 0; i < segments.Length; i++)
        {
            combined = Path.Combine(combined, segments[i]);
        }

        string fullPath = Path.GetFullPath(combined);
        if (!fullPath.StartsWith(targetRootWithSep, PathComparison))
        {
            throw new InvalidDataException($"Destination path '{destinationRelativePath}' escapes target directory.");
        }

        return new DestinationSpec(string.Join("/", segments), fullPath, segments);
    }

    private static bool TryMatchSafeRegularFile(
        string rawEntryPath,
        Dictionary<string, DestinationSpec> allowlist,
        out DestinationSpec destination)
    {
        destination = default;
        if (!TryNormalizeSafeArchivePath(rawEntryPath, out var segments))
        {
            return false;
        }

        string fullNormalized = string.Join("/", segments);
        if (allowlist.TryGetValue(fullNormalized, out destination))
        {
            return true;
        }

        if (segments.Length > 1)
        {
            string afterFirst = string.Join("/", segments, 1, segments.Length - 1);
            if (allowlist.TryGetValue(afterFirst, out destination))
            {
                return true;
            }
        }

        string basename = segments[segments.Length - 1];
        return allowlist.TryGetValue(basename, out destination);
    }

    private static bool MatchesAllowlistEvenIfUnsafe(
        string rawEntryPath,
        Dictionary<string, DestinationSpec> allowlist)
    {
        if (TryMatchSafeRegularFile(rawEntryPath, allowlist, out _))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(rawEntryPath))
        {
            return false;
        }

        string normalized = rawEntryPath.Replace('\\', '/').TrimEnd('/');
        int slash = normalized.LastIndexOf('/');
        string trailing = slash >= 0 ? normalized.Substring(slash + 1) : normalized;
        return trailing.Length > 0 && allowlist.ContainsKey(trailing);
    }

    private static bool TryNormalizeSafeArchivePath(string rawEntryPath, out string[] segments)
    {
        segments = Array.Empty<string>();
        if (string.IsNullOrWhiteSpace(rawEntryPath))
            return false;
        if (rawEntryPath.IndexOf('\0') >= 0 || rawEntryPath.IndexOf(':') >= 0)
            return false;

        string normalized = rawEntryPath.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal))
            return false;

        var parts = normalized.Split('/');
        var result = new List<string>(parts.Length);
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Length == 0 || part == ".")
                continue;
            if (part == "..")
                return false;
            result.Add(part);
        }

        if (result.Count == 0)
            return false;

        segments = result.ToArray();
        return true;
    }

    private static string NormalizeDirectoryRoot(string fullPath)
    {
        string root = Path.GetPathRoot(fullPath) ?? string.Empty;
        if (fullPath.Length > root.Length)
        {
            fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        return fullPath;
    }

    private static void EnsureSafeParentDirectoryChain(string targetRoot, string[] segments)
    {
        EnsureNotReparsePoint(targetRoot, "Target directory");
        string current = targetRoot;
        for (int i = 0; i < segments.Length - 1; i++)
        {
            current = Path.Combine(current, segments[i]);
            if (Directory.Exists(current))
            {
                EnsureNotReparsePoint(current, "Target subdirectory");
            }
            else if (File.Exists(current))
            {
                throw new InvalidDataException($"Cannot create directory '{current}' because a file already exists at that path.");
            }
            else
            {
                Directory.CreateDirectory(current);
                EnsureNotReparsePoint(current, "Target subdirectory");
            }
        }
    }

    private static void EnsureNotReparsePoint(string path, string description)
    {
        FileAttributes attrs = File.GetAttributes(path);
        if ((attrs & FileAttributes.ReparsePoint) != 0)
        {
            throw new InvalidDataException($"{description} '{path}' is a reparse point / symlink, which is disallowed.");
        }
    }

    private static void AddDecompressedBytes(ref long total, long delta, long limit)
    {
        if (delta < 0 || delta > limit - total)
        {
            throw new InvalidDataException("Decompressed archive stream exceeded safety limit.");
        }
        total += delta;
    }

    private static int ReadFullBlock(Stream stream, byte[] buffer, int count, CancellationToken token)
    {
        int total = 0;
        while (total < count)
        {
            token.ThrowIfCancellationRequested();
            int n = stream.Read(buffer, total, count - total);
            if (n == 0)
            {
                break;
            }
            total += n;
        }
        return total;
    }

    private static byte[] ReadExactBytes(
        Stream stream,
        int count,
        CancellationToken token,
        ref long totalDecompressed,
        long maxDecompressed)
    {
        var data = new byte[count];
        int read = ReadFullBlock(stream, data, count, token);
        if (read != count)
        {
            throw new InvalidDataException("Truncated TAR metadata block.");
        }
        AddDecompressedBytes(ref totalDecompressed, count, maxDecompressed);
        return data;
    }

    private static void DrainExact(
        Stream stream,
        long byteCount,
        byte[] scratch,
        CancellationToken token,
        ref long totalDecompressed,
        long maxDecompressed,
        Action reportProgress)
    {
        long remaining = byteCount;
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            int toRead = (int)Math.Min(scratch.Length, remaining);
            int n = stream.Read(scratch, 0, toRead);
            if (n == 0)
            {
                throw new InvalidDataException("Truncated TAR entry while draining.");
            }
            AddDecompressedBytes(ref totalDecompressed, n, maxDecompressed);
            remaining -= n;
            reportProgress();
        }
    }

    private static bool IsAllZero(byte[] block)
    {
        for (int i = 0; i < block.Length; i++)
        {
            if (block[i] != 0) return false;
        }
        return true;
    }

    private static void VerifyTarHeaderChecksum(byte[] header)
    {
        long stored = ParseTarOctal(header, 148, 8);
        long unsignedSum = 0;
        long signedSum = 0;

        for (int i = 0; i < TarBlockSize; i++)
        {
            byte b = (i >= 148 && i < 156) ? (byte)' ' : header[i];
            unsignedSum += b;
            signedSum += (sbyte)b;
        }

        if (stored != unsignedSum && stored != signedSum)
        {
            throw new InvalidDataException("Invalid TAR header checksum.");
        }
    }

    private static long ParseTarSize(byte[] header)
    {
        if ((header[124] & 0x80) != 0)
        {
            if ((header[124] & 0x40) != 0)
            {
                throw new InvalidDataException("Negative GNU base-256 TAR size is not supported.");
            }

            long value = header[124] & 0x7F;
            for (int i = 125; i < 136; i++)
            {
                if (value > (long.MaxValue >> 8))
                {
                    throw new InvalidDataException("GNU base-256 TAR size overflow.");
                }
                value = (value << 8) | header[i];
            }
            return value;
        }

        return ParseTarOctal(header, 124, 12);
    }

    private static long ParseTarOctal(byte[] buffer, int offset, int length)
    {
        int end = offset + length;
        int pos = offset;
        while (pos < end && (buffer[pos] == (byte)' ' || buffer[pos] == 0))
        {
            pos++;
        }

        long value = 0;
        bool sawDigit = false;
        while (pos < end)
        {
            byte b = buffer[pos];
            if (b == 0 || b == (byte)' ')
            {
                break;
            }
            if (b < (byte)'0' || b > (byte)'7')
            {
                throw new InvalidDataException("Invalid octal digit in TAR header.");
            }
            if (value > (long.MaxValue >> 3))
            {
                throw new InvalidDataException("Octal field overflow in TAR header.");
            }
            value = (value << 3) | (uint)(b - (byte)'0');
            sawDigit = true;
            pos++;
        }

        return sawDigit ? value : 0L;
    }

    private static string ExtractHeaderPath(byte[] header)
    {
        string name = ReadNullTerminatedUtf8(header, 0, 100);
        // Only POSIX USTAR ("ustar\0") uses bytes 345..499 as path prefix; GNU tar ("ustar ")
        // repurposes those bytes for timestamps/sparse headers.
        bool isPosixUstar = header[257] == (byte)'u'
            && header[258] == (byte)'s'
            && header[259] == (byte)'t'
            && header[260] == (byte)'a'
            && header[261] == (byte)'r'
            && header[262] == 0;

        if (isPosixUstar && header[345] != 0)
        {
            string prefix = ReadNullTerminatedUtf8(header, 345, 155);
            if (prefix.Length > 0)
            {
                return prefix.EndsWith("/", StringComparison.Ordinal)
                    ? prefix + name
                    : prefix + "/" + name;
            }
        }

        return name;
    }

    private static string ReadNullTerminatedUtf8(byte[] buffer, int offset, int maxLength)
    {
        int len = 0;
        while (len < maxLength && buffer[offset + len] != 0)
        {
            len++;
        }
        return len == 0 ? string.Empty : Encoding.UTF8.GetString(buffer, offset, len);
    }

    private static string DecodeUtf8TrimNulls(byte[] data)
    {
        int len = data.Length;
        while (len > 0 && data[len - 1] == 0)
        {
            len--;
        }
        return len == 0 ? string.Empty : Encoding.UTF8.GetString(data, 0, len);
    }

    private static void ParsePaxHeader(byte[] data, out string? path, out long? size)
    {
        path = null;
        size = null;

        int pos = 0;
        while (pos < data.Length)
        {
            int spaceIdx = Array.IndexOf(data, (byte)' ', pos);
            if (spaceIdx <= pos)
            {
                throw new InvalidDataException("Malformed PAX extended header record (missing length delimiter).");
            }

            string lenStr = Encoding.ASCII.GetString(data, pos, spaceIdx - pos);
            if (!int.TryParse(lenStr, NumberStyles.None, CultureInfo.InvariantCulture, out int recordLen)
                || recordLen <= (spaceIdx - pos) + 2
                || pos + recordLen > data.Length)
            {
                throw new InvalidDataException("Malformed PAX extended header record length.");
            }

            int recordEnd = pos + recordLen;
            if (data[recordEnd - 1] != (byte)'\n')
            {
                throw new InvalidDataException("Malformed PAX extended header record (missing newline terminator).");
            }

            int kvStart = spaceIdx + 1;
            int kvLen = recordEnd - 1 - kvStart;
            int eqIdx = Array.IndexOf(data, (byte)'=', kvStart, kvLen);
            if (eqIdx > kvStart)
            {
                string key = Encoding.UTF8.GetString(data, kvStart, eqIdx - kvStart);
                int valStart = eqIdx + 1;
                int valLen = (recordEnd - 1) - valStart;

                if (key == "path")
                {
                    path = Encoding.UTF8.GetString(data, valStart, valLen);
                }
                else if (key == "size")
                {
                    string sizeStr = Encoding.ASCII.GetString(data, valStart, valLen);
                    if (!long.TryParse(sizeStr, NumberStyles.None, CultureInfo.InvariantCulture, out long parsedSize)
                        || parsedSize < 0)
                    {
                        throw new InvalidDataException("Invalid PAX size attribute.");
                    }
                    size = parsedSize;
                }
            }

            pos = recordEnd;
        }
    }

    /// <summary>
    /// Pure-C# streaming BZip2 decoder supporting standard multi-block and concatenated
    /// BZip2 streams with per-block and combined stream CRC32 verification.
    /// </summary>
    internal sealed class BZip2ReadStream : Stream
    {
        private const int MaxAlphaSize = 258;
        private const int MaxCodeLen = 20;
        private const int MaxGroups = 6;
        private const int GroupSize = 50;
        private const int MaxSelectorsField = 32768;
        private const int InputBufferSize = 32768;

        private const ulong BlockHeaderMagic = 0x314159265359UL;
        private const ulong StreamEndMagic = 0x177245385090UL;

        private static readonly uint[] Crc32Table = BuildCrc32Table();

        private readonly Stream _inner;
        private readonly bool _leaveOpen;
        private readonly CancellationToken _token;
        private readonly byte[] _inBuf = new byte[InputBufferSize];

        private readonly byte[] _seqToUnseq = new byte[256];
        private readonly byte[] _mtf = new byte[256];
        private readonly int[] _unzftab = new int[256];
        private readonly int[] _cftab = new int[257];
        private readonly byte[] _selectorMtf = new byte[MaxSelectorsField];
        private readonly byte[] _selector = new byte[MaxSelectorsField];
        private readonly byte[][] _codeLengths = AllocateByteMatrix(MaxGroups, MaxAlphaSize);
        private readonly int[][] _limit = AllocateIntMatrix(MaxGroups, MaxCodeLen + 3);
        private readonly int[][] _base = AllocateIntMatrix(MaxGroups, MaxCodeLen + 3);
        private readonly int[][] _perm = AllocateIntMatrix(MaxGroups, MaxAlphaSize);
        private readonly int[] _minLens = new int[MaxGroups];
        private readonly int[] _maxLens = new int[MaxGroups];

        private int _inBufPos;
        private int _inBufLen;
        private ulong _bitBuffer;
        private int _bitCount;

        private int _maxBlockSize;
        private uint[] _tt;

        private uint _combinedCrc;
        private uint _blockCrc;
        private uint _storedBlockCrc;
        private uint _tPos;
        private int _bwtRemaining;
        private int _rleLastByte;
        private int _rleSameCount;
        private int _rlePendingRepeats;
        private byte _rlePendingByte;
        private bool _inBlock;
        private bool _eof;
        private bool _disposed;

        internal BZip2ReadStream(Stream inner, bool leaveOpen = false, CancellationToken token = default)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            if (!inner.CanRead)
                throw new ArgumentException("Underlying stream must be readable.", nameof(inner));
            _leaveOpen = leaveOpen;
            _token = token;

            int level = ReadStreamHeader();
            _maxBlockSize = level * 100000;
            _tt = new uint[_maxBlockSize];
        }

        public override bool CanRead => !_disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(BZip2ReadStream));
            if (buffer == null) throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || count < 0 || offset + count > buffer.Length)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (count == 0) return 0;

            int totalRead = 0;
            uint[] crcTable = Crc32Table;

            while (totalRead < count)
            {
                if (_rlePendingRepeats > 0)
                {
                    int toEmit = Math.Min(_rlePendingRepeats, count - totalRead);
                    byte ch = _rlePendingByte;
                    uint crc = _blockCrc;
                    int dst = offset + totalRead;
                    for (int i = 0; i < toEmit; i++)
                    {
                        buffer[dst + i] = ch;
                        crc = (crc << 8) ^ crcTable[(crc >> 24) ^ ch];
                    }
                    _blockCrc = crc;
                    totalRead += toEmit;
                    _rlePendingRepeats -= toEmit;
                    continue;
                }

                if (!_inBlock)
                {
                    if (_eof) break;
                    if (!BeginNextBlock())
                    {
                        _eof = true;
                        break;
                    }
                    continue;
                }

                if (_bwtRemaining == 0)
                {
                    uint computedCrc = ~_blockCrc;
                    if (computedCrc != _storedBlockCrc)
                    {
                        throw new InvalidDataException("BZip2 block CRC32 mismatch.");
                    }
                    _combinedCrc = ((_combinedCrc << 1) | (_combinedCrc >> 31)) ^ computedCrc;
                    _inBlock = false;
                    continue;
                }

                uint entry = _tt[_tPos];
                byte b = (byte)(entry & 0xFFu);
                _tPos = entry >> 8;
                _bwtRemaining--;

                buffer[offset + totalRead++] = b;
                _blockCrc = (_blockCrc << 8) ^ crcTable[(_blockCrc >> 24) ^ b];

                if (b == _rleLastByte)
                {
                    _rleSameCount++;
                    if (_rleSameCount == 4)
                    {
                        if (_bwtRemaining == 0)
                        {
                            throw new InvalidDataException("Truncated BZip2 RLE1 run count.");
                        }

                        uint countEntry = _tt[_tPos];
                        int extraCount = (int)(countEntry & 0xFFu);
                        _tPos = countEntry >> 8;
                        _bwtRemaining--;

                        _rlePendingByte = b;
                        _rlePendingRepeats = extraCount;
                        _rleLastByte = -1;
                        _rleSameCount = 0;
                    }
                }
                else
                {
                    _rleLastByte = b;
                    _rleSameCount = 1;
                }
            }

            return totalRead;
        }

        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                _disposed = true;
                if (disposing && !_leaveOpen)
                {
                    _inner.Dispose();
                }
            }
            base.Dispose(disposing);
        }

        private int ReadStreamHeader()
        {
            int b0 = ReadNextCompressedByte();
            int b1 = ReadNextCompressedByte();
            int b2 = ReadNextCompressedByte();
            int b3 = ReadNextCompressedByte();

            if (b0 != 'B' || b1 != 'Z' || b2 != 'h' || b3 < '1' || b3 > '9')
            {
                throw new InvalidDataException("Invalid BZip2 stream header.");
            }

            return b3 - '0';
        }

        private bool BeginNextBlock()
        {
            while (true)
            {
                _token.ThrowIfCancellationRequested();

                ulong hi = ReadBitsUInt32(24);
                ulong lo = ReadBitsUInt32(24);
                ulong magic = (hi << 24) | lo;

                if (magic == BlockHeaderMagic)
                {
                    DecodeBlock();
                    return true;
                }

                if (magic == StreamEndMagic)
                {
                    uint storedCombinedCrc = ReadBitsUInt32(32);
                    if (storedCombinedCrc != _combinedCrc)
                    {
                        throw new InvalidDataException("BZip2 combined stream CRC32 mismatch.");
                    }

                    // Discard 0..7 padding bits at end of stream to reach the next byte boundary.
                    _bitCount = 0;
                    _bitBuffer = 0;

                    int nextByte = ReadNextCompressedByte();
                    if (nextByte < 0)
                    {
                        return false;
                    }

                    // Support concatenated BZip2 streams (e.g. pbzip2 or concatenated .bz2).
                    int b1 = ReadNextCompressedByte();
                    int b2 = ReadNextCompressedByte();
                    int b3 = ReadNextCompressedByte();
                    if (nextByte == 'B' && b1 == 'Z' && b2 == 'h' && b3 >= '1' && b3 <= '9')
                    {
                        _combinedCrc = 0;
                        int nextMaxBlock = (b3 - '0') * 100000;
                        if (nextMaxBlock > _tt.Length)
                        {
                            _tt = new uint[nextMaxBlock];
                        }
                        _maxBlockSize = nextMaxBlock;
                        continue;
                    }

                    throw new InvalidDataException("Unexpected trailing data after BZip2 end-of-stream marker.");
                }

                throw new InvalidDataException("Invalid BZip2 block header magic.");
            }
        }

        private void DecodeBlock()
        {
            _storedBlockCrc = ReadBitsUInt32(32);
            bool randomized = ReadBit() != 0;
            if (randomized)
            {
                throw new InvalidDataException("Randomized BZip2 blocks are not supported.");
            }

            int origPtr = (int)ReadBitsUInt32(24);

            // Symbol in-use bitmap (16 groups x 16 symbols)
            uint inUse16 = ReadBitsUInt32(16);
            int nInUse = 0;
            for (int i = 0; i < 16; i++)
            {
                if ((inUse16 & (1u << (15 - i))) != 0)
                {
                    uint inUseLow = ReadBitsUInt32(16);
                    int baseSym = i << 4;
                    for (int j = 0; j < 16; j++)
                    {
                        if ((inUseLow & (1u << (15 - j))) != 0)
                        {
                            _seqToUnseq[nInUse++] = (byte)(baseSym + j);
                        }
                    }
                }
            }

            if (nInUse <= 0)
            {
                throw new InvalidDataException("BZip2 block has no symbols in use.");
            }

            int alphaSize = nInUse + 2;
            int eob = nInUse + 1;

            int nGroups = (int)ReadBitsUInt32(3);
            if (nGroups < 2 || nGroups > MaxGroups)
            {
                throw new InvalidDataException("Invalid BZip2 Huffman table count.");
            }

            int nSelectors = (int)ReadBitsUInt32(15);
            if (nSelectors < 1 || nSelectors > MaxSelectorsField)
            {
                throw new InvalidDataException("Invalid BZip2 selector count.");
            }

            // Read unary MTF-encoded selectors
            for (int i = 0; i < nSelectors; i++)
            {
                int j = 0;
                while (ReadBit() != 0)
                {
                    j++;
                    if (j >= nGroups)
                    {
                        throw new InvalidDataException("Invalid BZip2 Huffman selector index.");
                    }
                }
                _selectorMtf[i] = (byte)j;
            }

            // Undo MTF on selectors
            var pos = new byte[MaxGroups];
            for (int v = 0; v < nGroups; v++) pos[v] = (byte)v;
            for (int i = 0; i < nSelectors; i++)
            {
                int v = _selectorMtf[i];
                byte tmp = pos[v];
                while (v > 0)
                {
                    pos[v] = pos[v - 1];
                    v--;
                }
                pos[0] = tmp;
                _selector[i] = tmp;
            }

            // Read delta-coded Huffman code lengths for each table
            for (int t = 0; t < nGroups; t++)
            {
                int curr = (int)ReadBitsUInt32(5);
                byte[] lengths = _codeLengths[t];
                for (int i = 0; i < alphaSize; i++)
                {
                    while (true)
                    {
                        if (curr < 1 || curr > MaxCodeLen)
                        {
                            throw new InvalidDataException("Invalid BZip2 Huffman code length.");
                        }
                        if (ReadBit() == 0) break;
                        if (ReadBit() == 0) curr++;
                        else curr--;
                    }
                    lengths[i] = (byte)curr;
                }

                BuildHuffmanDecodeTable(t, alphaSize);
            }

            // Initialize MTF table with actual byte values and clear frequency table
            for (int i = 0; i < nInUse; i++)
            {
                _mtf[i] = _seqToUnseq[i];
            }
            Array.Clear(_unzftab, 0, 256);

            int groupNo = -1;
            int groupPos = 0;
            int currentTable = 0;
            int[] currentLimit = _limit[0];
            int[] currentBase = _base[0];
            int[] currentPerm = _perm[0];
            int currentMinLen = _minLens[0];
            int currentMaxLen = _maxLens[0];

            int DecodeSymbol()
            {
                if (groupPos == 0)
                {
                    groupNo++;
                    if (groupNo >= nSelectors)
                    {
                        throw new InvalidDataException("BZip2 selector count exceeded during block decode.");
                    }
                    groupPos = GroupSize;
                    currentTable = _selector[groupNo];
                    currentLimit = _limit[currentTable];
                    currentBase = _base[currentTable];
                    currentPerm = _perm[currentTable];
                    currentMinLen = _minLens[currentTable];
                    currentMaxLen = _maxLens[currentTable];
                }
                groupPos--;

                int zn = currentMinLen;
                int zvec = (int)ReadBitsUInt32(zn);
                while (zvec > currentLimit[zn])
                {
                    zn++;
                    if (zn > currentMaxLen)
                    {
                        throw new InvalidDataException("Invalid BZip2 Huffman code encountered.");
                    }
                    zvec = (zvec << 1) | ReadBit();
                }

                int idx = zvec - currentBase[zn];
                if (idx < 0 || idx >= alphaSize)
                {
                    throw new InvalidDataException("Invalid BZip2 Huffman symbol index.");
                }
                return currentPerm[idx];
            }

            // Decode MTF + RLE2 (RUNA/RUNB) symbols into BWT block
            int nblock = 0;
            int maxBlock = _maxBlockSize;
            uint[] tt = _tt;
            byte[] mtf = _mtf;
            int[] unzftab = _unzftab;

            int nextSym = DecodeSymbol();
            while (nextSym != eob)
            {
                if (nextSym == 0 || nextSym == 1)
                {
                    long runLen = 0;
                    long weight = 1;
                    while (nextSym == 0 || nextSym == 1)
                    {
                        runLen += (nextSym == 0 ? 1L : 2L) * weight;
                        if (runLen > maxBlock - nblock)
                        {
                            throw new InvalidDataException("BZip2 RLE2 run exceeds block size.");
                        }
                        weight <<= 1;
                        nextSym = DecodeSymbol();
                    }

                    byte ch = mtf[0];
                    int count = (int)runLen;
                    unzftab[ch] += count;
                    for (int k = 0; k < count; k++)
                    {
                        tt[nblock++] = ch;
                    }
                }
                else
                {
                    if (nblock >= maxBlock)
                    {
                        throw new InvalidDataException("BZip2 block exceeds declared block size.");
                    }

                    int nn = nextSym - 1;
                    if (nn >= nInUse)
                    {
                        throw new InvalidDataException("Invalid BZip2 MTF symbol index.");
                    }

                    byte uc = mtf[nn];
                    while (nn > 0)
                    {
                        mtf[nn] = mtf[nn - 1];
                        nn--;
                    }
                    mtf[0] = uc;

                    unzftab[uc]++;
                    tt[nblock++] = uc;
                    nextSym = DecodeSymbol();
                }
            }

            if (origPtr < 0 || origPtr >= nblock)
            {
                throw new InvalidDataException("Invalid BZip2 BWT origin pointer.");
            }

            // Inverse Burrows-Wheeler Transform (O(N) counting sort)
            _cftab[0] = 0;
            for (int i = 1; i <= 256; i++)
            {
                _cftab[i] = _cftab[i - 1] + unzftab[i - 1];
            }
            if (_cftab[256] != nblock)
            {
                throw new InvalidDataException("BZip2 inverse BWT frequency table mismatch.");
            }

            for (int i = 0; i < nblock; i++)
            {
                byte ch = (byte)(tt[i] & 0xFFu);
                int dstIdx = _cftab[ch]++;
                tt[dstIdx] |= ((uint)i << 8);
            }

            _tPos = tt[origPtr] >> 8;
            _bwtRemaining = nblock;
            _blockCrc = 0xFFFFFFFFu;
            _rleLastByte = -1;
            _rleSameCount = 0;
            _rlePendingRepeats = 0;
            _rlePendingByte = 0;
            _inBlock = true;
        }

        private void BuildHuffmanDecodeTable(int tableIndex, int alphaSize)
        {
            byte[] lengths = _codeLengths[tableIndex];
            int minLen = MaxCodeLen;
            int maxLen = 1;

            for (int i = 0; i < alphaSize; i++)
            {
                int l = lengths[i];
                if (l < minLen) minLen = l;
                if (l > maxLen) maxLen = l;
            }

            _minLens[tableIndex] = minLen;
            _maxLens[tableIndex] = maxLen;

            int[] perm = _perm[tableIndex];
            int[] baseTab = _base[tableIndex];
            int[] limit = _limit[tableIndex];

            int pp = 0;
            for (int i = minLen; i <= maxLen; i++)
            {
                for (int j = 0; j < alphaSize; j++)
                {
                    if (lengths[j] == i)
                    {
                        perm[pp++] = j;
                    }
                }
            }

            Array.Clear(baseTab, 0, baseTab.Length);
            Array.Clear(limit, 0, limit.Length);

            for (int i = 0; i < alphaSize; i++)
            {
                baseTab[lengths[i] + 1]++;
            }
            for (int i = 1; i < baseTab.Length; i++)
            {
                baseTab[i] += baseTab[i - 1];
            }

            int vec = 0;
            for (int i = minLen; i <= maxLen; i++)
            {
                vec += baseTab[i + 1] - baseTab[i];
                limit[i] = vec - 1;
                vec <<= 1;
            }

            for (int i = minLen + 1; i <= maxLen; i++)
            {
                baseTab[i] = ((limit[i - 1] + 1) << 1) - baseTab[i];
            }
        }

        private uint ReadBitsUInt32(int count)
        {
            while (_bitCount < count)
            {
                int b = ReadNextCompressedByte();
                if (b < 0)
                {
                    throw new InvalidDataException("Unexpected end of BZip2 stream.");
                }
                _bitBuffer = (_bitBuffer << 8) | (uint)b;
                _bitCount += 8;
            }

            _bitCount -= count;
            return (uint)((_bitBuffer >> _bitCount) & ((1UL << count) - 1UL));
        }

        private int ReadBit()
        {
            if (_bitCount == 0)
            {
                int b = ReadNextCompressedByte();
                if (b < 0)
                {
                    throw new InvalidDataException("Unexpected end of BZip2 stream.");
                }
                _bitBuffer = (uint)b;
                _bitCount = 8;
            }

            _bitCount--;
            return (int)((_bitBuffer >> _bitCount) & 1UL);
        }

        private int ReadNextCompressedByte()
        {
            if (_inBufPos >= _inBufLen)
            {
                _token.ThrowIfCancellationRequested();
                _inBufLen = _inner.Read(_inBuf, 0, _inBuf.Length);
                _inBufPos = 0;
                if (_inBufLen == 0)
                {
                    return -1;
                }
            }
            return _inBuf[_inBufPos++];
        }

        private static uint[] BuildCrc32Table()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i << 24;
                for (int bit = 0; bit < 8; bit++)
                {
                    c = (c & 0x80000000u) != 0 ? (c << 1) ^ 0x04C11DB7u : (c << 1);
                }
                table[i] = c;
            }
            return table;
        }

        private static byte[][] AllocateByteMatrix(int rows, int cols)
        {
            var m = new byte[rows][];
            for (int i = 0; i < rows; i++) m[i] = new byte[cols];
            return m;
        }

        private static int[][] AllocateIntMatrix(int rows, int cols)
        {
            var m = new int[rows][];
            for (int i = 0; i < rows; i++) m[i] = new int[cols];
            return m;
        }
    }
}
