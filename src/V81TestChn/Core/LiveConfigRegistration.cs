using System;
using System.Reflection;
using System.Linq.Expressions;
using BepInEx.Bootstrap;
using BepInEx.Configuration;

namespace V81TestChn;

internal static class LiveConfigRegistration
{
    internal static void RegisterBool(ConfigEntry<bool> entry, bool requiresRestart = false)
        => Register(entry, "BoolCheckBoxConfigItem", requiresRestart);

    internal static void RegisterMainMenuBool(ConfigEntry<bool> entry, string name, Func<bool> isMainMenu, string reason)
        => Register(entry, "BoolCheckBoxConfigItem", false,
            optionsFactory: assembly => CreateMainMenuOptions(assembly, "LethalConfig.ConfigItems.Options.BoolCheckBoxOptions", name, isMainMenu, reason));

    internal static void RegisterMainMenuEnum<T>(ConfigEntry<T> entry, string name, Func<bool> isMainMenu, string reason) where T : Enum
        => Register(entry, "EnumDropDownConfigItem`1", false, typeof(T),
            optionsFactory: assembly => CreateMainMenuOptions(assembly, "LethalConfig.ConfigItems.Options.EnumDropDownOptions", name, isMainMenu, reason));

    internal static void RegisterFloat(ConfigEntry<float> entry, bool requiresRestart = false)
        => Register(entry, "FloatSliderConfigItem", requiresRestart);

    internal static void RegisterString(ConfigEntry<string> entry, bool requiresRestart = false)
        => Register(entry, "TextInputFieldConfigItem", requiresRestart);

    internal static void RegisterEnum<T>(ConfigEntry<T> entry) where T : Enum
        => Register(entry, "EnumDropDownConfigItem`1", false, typeof(T));

    private static void Register(ConfigEntryBase entry, string itemType, bool requiresRestart, Type? enumType = null,
        Func<Assembly, object>? optionsFactory = null)
    {
        if (!Chainloader.PluginInfos.TryGetValue("ainavt.lc.lethalconfig", out var plugin)) return;
        try
        {
            var assembly = plugin.Instance.GetType().Assembly;
            var type = assembly.GetType("LethalConfig.ConfigItems." + itemType, true)!;
            if (enumType != null) type = type.MakeGenericType(enumType);
            object options = optionsFactory?.Invoke(assembly) ?? requiresRestart;
            var item = Activator.CreateInstance(type, entry, options);
            var baseType = assembly.GetType("LethalConfig.ConfigItems.BaseConfigItem", true)!;
            assembly.GetType("LethalConfig.LethalConfigManager", true)!
                .GetMethod("AddConfigItem", new[] { baseType, typeof(Assembly) })!
                .Invoke(null, new[] { item, typeof(Plugin).Assembly });
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"Config setting registration failed: {ex.Message}"); }
    }

    private static object CreateMainMenuOptions(Assembly assembly, string optionsTypeName, string name, Func<bool> isMainMenu, string reason)
    {
        var type = assembly.GetType(optionsTypeName, true)!;
        var options = Activator.CreateInstance(type)!;
        type.GetProperty("Name")!.SetValue(options, name);
        type.GetProperty("RequiresRestart")!.SetValue(options, false);
        var property = type.GetProperty("CanModifyCallback")!;
        var result = property.PropertyType.GetMethod("Invoke")!.ReturnType;
        var allowed = Expression.Invoke(Expression.Constant(isMainMenu));
        var callback = Expression.Condition(allowed,
            Expression.Call(result, "True", null),
            Expression.Call(result, "False", null, Expression.Constant(reason)));
        property.SetValue(options, Expression.Lambda(property.PropertyType, callback).Compile());
        return options;
    }
}
