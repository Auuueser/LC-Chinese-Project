using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace V81TestChn;

internal static class PrecompressedTextureLoader
{
    private const uint Bc1PatchMagic = 0x50313856u; // "V81P" little-endian
    private const uint Bc1PatchVersion = 1u;
    private const uint UnityFormatDxt1 = 10u;
    private const int Bc1PatchHeaderBytes = 28;
    private const int Bc1PatchEntryHeaderBytes = 16;
    private const int MaxBc1PatchFileBytes = 2 * 1024 * 1024;

    internal readonly struct Bc1PatchEntry
    {
        public Bc1PatchEntry(int mipLevel, int dstX, int dstY, int patchWidth, int patchHeight, int dataOffset, int dataLength)
        {
            MipLevel = mipLevel;
            DstX = dstX;
            DstY = dstY;
            PatchWidth = patchWidth;
            PatchHeight = patchHeight;
            DataOffset = dataOffset;
            DataLength = dataLength;
        }

        public int MipLevel { get; }
        public int DstX { get; }
        public int DstY { get; }
        public int PatchWidth { get; }
        public int PatchHeight { get; }
        public int DataOffset { get; }
        public int DataLength { get; }
    }

    public static Texture2D? LoadBc1(
        string path,
        int width,
        int height,
        bool mipChain,
        out string? error) =>
        LoadCompressed(path, width, height, mipChain, TextureFormat.DXT1, 8, "DXT1/BC1", out error);

    public static Texture2D? LoadBc3(
        string path,
        int width,
        int height,
        bool mipChain,
        out string? error)
        => LoadCompressed(path, width, height, mipChain, TextureFormat.DXT5, 16, "DXT5/BC3", out error);

    public static Texture2D? LoadBc7(
        string path,
        int width,
        int height,
        bool mipChain,
        out string? error)
        => LoadCompressed(path, width, height, mipChain, TextureFormat.BC7, 16, "BC7", out error);

    public static Texture2D? LoadBc1Patch(
        string path,
        Texture2D? baseTexture,
        int width,
        int height,
        out string? error)
    {
        error = null;
        Texture2D? texture = null;
        try
        {
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.DXT1))
            {
                error = "DXT1/BC1 is not supported by this graphics device";
                return null;
            }

            if ((SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) == 0)
            {
                error = "Graphics.CopyTexture basic support is unavailable on this graphics device";
                return null;
            }

            if (baseTexture == null)
            {
                error = "vanilla base Texture2D is required for DXT1 GPU patching";
                return null;
            }

            if (baseTexture.width != width || baseTexture.height != height || baseTexture.format != TextureFormat.DXT1)
            {
                error = $"base texture mismatch: expected {width}x{height} DXT1, got {baseTexture.width}x{baseTexture.height} {baseTexture.format}";
                return null;
            }

            var file = new FileInfo(path);
            if (!file.Exists)
            {
                error = "precompressed DXT1 patch file is missing";
                return null;
            }

            if (file.Length <= Bc1PatchHeaderBytes || file.Length > MaxBc1PatchFileBytes)
            {
                error = $"invalid DXT1 patch file size ({file.Length} bytes)";
                return null;
            }

            var data = File.ReadAllBytes(path);
            if (!TryParseBc1Patch(data, width, height, out var mipCount, out var entries, out error))
            {
                return null;
            }

            texture = new Texture2D(width, height, TextureFormat.DXT1, mipChain: true);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            Graphics.CopyTexture(baseTexture, texture);

            var activeMipCount = Math.Min(mipCount, Math.Min(texture.mipmapCount, baseTexture.mipmapCount));
            var i = 0;
            while (i < entries.Length)
            {
                var entry = entries[i];
                if (entry.MipLevel >= activeMipCount)
                {
                    i++;
                    continue;
                }

                var mipW = Math.Max(1, width >> entry.MipLevel);
                var mipH = Math.Max(1, height >> entry.MipLevel);
                var isFullMip = entry.DstX == 0 && entry.DstY == 0 && entry.PatchWidth == mipW && entry.PatchHeight == mipH;

                // Unity rejects new Texture2D(w, h, DXT1, false) when w < 4 or h < 4 (mips 2x2 and 1x1).
                // Upload the full contiguous mip tail (e.g. 64x64 down to 1x1) as a single mipmapped DXT1
                // Texture2D and copy each mip level cleanly on GPU via Graphics.CopyTexture.
                if (isFullMip && entry.PatchWidth >= 4 && entry.PatchHeight >= 4 &&
                    i + 1 < entries.Length && entries[i + 1].MipLevel == entry.MipLevel + 1)
                {
                    var tailStartMip = entry.MipLevel;
                    var expectedTailBytes = CalculateBc1ByteCount(mipW, mipH, mipChain: true);
                    var tailEnd = i;
                    long accumulatedBytes = 0;
                    var expectedMip = tailStartMip;
                    while (tailEnd < entries.Length && entries[tailEnd].MipLevel == expectedMip)
                    {
                        var tailEntry = entries[tailEnd];
                        var tmw = Math.Max(1, width >> expectedMip);
                        var tmh = Math.Max(1, height >> expectedMip);
                        if (tailEntry.DstX != 0 || tailEntry.DstY != 0 || tailEntry.PatchWidth != tmw || tailEntry.PatchHeight != tmh)
                        {
                            break;
                        }

                        accumulatedBytes += tailEntry.DataLength;
                        tailEnd++;
                        expectedMip++;
                    }

                    if (accumulatedBytes == expectedTailBytes)
                    {
                        var tailBytes = new byte[expectedTailBytes];
                        var writeOffset = 0;
                        for (var t = i; t < tailEnd; t++)
                        {
                            Buffer.BlockCopy(data, entries[t].DataOffset, tailBytes, writeOffset, entries[t].DataLength);
                            writeOffset += entries[t].DataLength;
                        }

                        Texture2D? tailTex = null;
                        try
                        {
                            tailTex = new Texture2D(mipW, mipH, TextureFormat.DXT1, mipChain: true);
                            tailTex.LoadRawTextureData(tailBytes);
                            tailTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                            var tailLevels = Math.Min(tailTex.mipmapCount, activeMipCount - tailStartMip);
                            for (var subMip = 0; subMip < tailLevels; subMip++)
                            {
                                Graphics.CopyTexture(tailTex, 0, subMip, texture, 0, tailStartMip + subMip);
                            }
                        }
                        finally
                        {
                            DestroyUnityObject(tailTex);
                        }

                        i = tailEnd;
                        continue;
                    }
                }

                if (entry.PatchWidth < 4 || entry.PatchHeight < 4)
                {
                    i++;
                    continue;
                }

                var patchBytes = new byte[entry.DataLength];
                Buffer.BlockCopy(data, entry.DataOffset, patchBytes, 0, entry.DataLength);

                Texture2D? patchTex = null;
                try
                {
                    patchTex = new Texture2D(entry.PatchWidth, entry.PatchHeight, TextureFormat.DXT1, mipChain: false);
                    patchTex.LoadRawTextureData(patchBytes);
                    patchTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);

                    if (isFullMip)
                    {
                        Graphics.CopyTexture(patchTex, 0, 0, texture, 0, entry.MipLevel);
                    }
                    else
                    {
                        Graphics.CopyTexture(
                            patchTex, 0, 0, 0, 0, entry.PatchWidth, entry.PatchHeight,
                            texture, 0, entry.MipLevel, entry.DstX, entry.DstY);
                    }
                }
                finally
                {
                    DestroyUnityObject(patchTex);
                }

                i++;
            }

            return texture;
        }
        catch (Exception ex)
        {
            DestroyUnityObject(texture);
            error = $"{ex.GetType().Name}: {ex.Message}";
            return null;
        }
    }

    internal static bool TryParseBc1Patch(
        byte[] data,
        int expectedWidth,
        int expectedHeight,
        out int mipCount,
        out Bc1PatchEntry[] entries,
        out string? error)
    {
        mipCount = 0;
        entries = Array.Empty<Bc1PatchEntry>();
        error = null;

        if (data == null || data.Length < Bc1PatchHeaderBytes)
        {
            error = "V81P patch data truncated before header";
            return false;
        }

        var magic = BitConverter.ToUInt32(data, 0);
        var version = BitConverter.ToUInt32(data, 4);
        var format = BitConverter.ToUInt32(data, 8);
        var width = BitConverter.ToUInt32(data, 12);
        var height = BitConverter.ToUInt32(data, 16);
        var headerMips = BitConverter.ToUInt32(data, 20);
        var entryCount = BitConverter.ToUInt32(data, 24);

        if (magic != Bc1PatchMagic)
        {
            error = $"invalid V81P magic: 0x{magic:X8}";
            return false;
        }

        if (version != Bc1PatchVersion)
        {
            error = $"unsupported V81P version: {version}";
            return false;
        }

        if (format != UnityFormatDxt1)
        {
            error = $"unsupported V81P texture format: {format}";
            return false;
        }

        var expectedMips = CalculateMipCount(expectedWidth, expectedHeight);
        if (width != (uint)expectedWidth || height != (uint)expectedHeight || headerMips != (uint)expectedMips)
        {
            error = $"V81P header mismatch: expected {expectedWidth}x{expectedHeight} ({expectedMips} mips), got {width}x{height} ({headerMips} mips)";
            return false;
        }

        if (entryCount == 0 || entryCount > 256)
        {
            error = $"invalid V81P entry count: {entryCount}";
            return false;
        }

        var parsed = new Bc1PatchEntry[entryCount];
        var offset = Bc1PatchHeaderBytes;
        for (var i = 0; i < parsed.Length; i++)
        {
            if (offset + Bc1PatchEntryHeaderBytes > data.Length)
            {
                error = $"V81P entry {i} header truncated";
                return false;
            }

            var mipLevel = BitConverter.ToUInt16(data, offset);
            var dstX = BitConverter.ToUInt16(data, offset + 2);
            var dstY = BitConverter.ToUInt16(data, offset + 4);
            var patchW = BitConverter.ToUInt16(data, offset + 6);
            var patchH = BitConverter.ToUInt16(data, offset + 8);
            var reserved = BitConverter.ToUInt16(data, offset + 10);
            var dataLen = BitConverter.ToUInt32(data, offset + 12);
            offset += Bc1PatchEntryHeaderBytes;

            if (reserved != 0 || mipLevel >= expectedMips)
            {
                error = $"V81P entry {i} has invalid mip/reserved ({mipLevel}/{reserved})";
                return false;
            }

            var mipW = Math.Max(1, expectedWidth >> mipLevel);
            var mipH = Math.Max(1, expectedHeight >> mipLevel);
            if (patchW == 0 || patchH == 0 || dstX + patchW > mipW || dstY + patchH > mipH)
            {
                error = $"V81P entry {i} out of bounds: ({dstX},{dstY},{patchW},{patchH}) in {mipW}x{mipH}";
                return false;
            }

            if (mipW >= 4 && mipH >= 4 && ((dstX & 3) != 0 || (dstY & 3) != 0 || (patchW & 3) != 0 || (patchH & 3) != 0))
            {
                error = $"V81P entry {i} is not 4x4 block aligned: ({dstX},{dstY},{patchW},{patchH})";
                return false;
            }

            var expectedDataLen = (long)Math.Max(1, (patchW + 3) / 4) * Math.Max(1, (patchH + 3) / 4) * 8;
            if (dataLen != expectedDataLen || offset + (long)dataLen > data.Length)
            {
                error = $"V81P entry {i} payload length invalid: expected {expectedDataLen}, got {dataLen}";
                return false;
            }

            parsed[i] = new Bc1PatchEntry(mipLevel, dstX, dstY, patchW, patchH, offset, (int)dataLen);
            offset += (int)dataLen;
        }

        if (offset != data.Length)
        {
            error = $"V81P trailing bytes: {data.Length - offset}";
            return false;
        }

        mipCount = expectedMips;
        entries = parsed;
        return true;
    }

    private static int CalculateMipCount(int width, int height)
    {
        var count = 1;
        while (width > 1 || height > 1)
        {
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
            count++;
        }

        return count;
    }

    private static Texture2D? LoadCompressed(
        string path,
        int width,
        int height,
        bool mipChain,
        TextureFormat format,
        int bytesPerBlock,
        string formatName,
        out string? error)
    {
        error = null;
        Texture2D? texture = null;
        try
        {
            if (!SystemInfo.SupportsTextureFormat(format))
            {
                error = $"{formatName} is not supported by this graphics device";
                return null;
            }

            var file = new FileInfo(path);
            if (!file.Exists)
            {
                error = "precompressed texture file is missing";
                return null;
            }

            var expectedBytes = CalculateCompressedByteCount(width, height, mipChain, bytesPerBlock);
            if (file.Length != expectedBytes)
            {
                error = $"expected {expectedBytes} bytes, got {file.Length}";
                return null;
            }

            var data = File.ReadAllBytes(path);
            texture = new Texture2D(width, height, format, mipChain);
            texture.LoadRawTextureData(data);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return texture;
        }
        catch (Exception ex)
        {
            DestroyUnityObject(texture);
            error = $"{ex.GetType().Name}: {ex.Message}";
            return null;
        }
    }

    public static long CalculateBc3ByteCount(int width, int height, bool mipChain)
        => CalculateCompressedByteCount(width, height, mipChain, 16);

    public static long CalculateBc7ByteCount(int width, int height, bool mipChain)
        => CalculateCompressedByteCount(width, height, mipChain, 16);

    public static long CalculateBc1ByteCount(int width, int height, bool mipChain)
        => CalculateCompressedByteCount(width, height, mipChain, 8);

    private static long CalculateCompressedByteCount(
        int width,
        int height,
        bool mipChain,
        int bytesPerBlock)
    {
        long total = 0;
        while (true)
        {
            total += (long)Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * bytesPerBlock;
            if (!mipChain || (width == 1 && height == 1))
            {
                return total;
            }

            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }
    }

    private static void DestroyUnityObject(UnityEngine.Object? value)
    {
        if (value == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            UnityEngine.Object.Destroy(value);
        }
        else
        {
            UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
