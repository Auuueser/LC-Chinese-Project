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

    internal static void RegisterMainMenuBool(ConfigEntry<bool> entry)
        => Register(entry, "BoolCheckBoxConfigItem", false, mainMenuOnly: true);

    internal static void RegisterFloat(ConfigEntry<float> entry, bool requiresRestart = false)
        => Register(entry, "FloatSliderConfigItem", requiresRestart);

    internal static void RegisterEnum<T>(ConfigEntry<T> entry) where T : Enum
        => Register(entry, "EnumDropDownConfigItem`1", false, typeof(T));

    private static void Register(ConfigEntryBase entry, string itemType, bool requiresRestart, Type? enumType = null, bool mainMenuOnly = false)
    {
        if (!Chainloader.PluginInfos.TryGetValue("ainavt.lc.lethalconfig", out var plugin)) return;
        try
        {
            var assembly = plugin.Instance.GetType().Assembly;
            var type = assembly.GetType("LethalConfig.ConfigItems." + itemType, true)!;
            if (enumType != null) type = type.MakeGenericType(enumType);
            object options = mainMenuOnly ? CreateMainMenuOptions(assembly) : requiresRestart;
            var item = Activator.CreateInstance(type, entry, options);
            var baseType = assembly.GetType("LethalConfig.ConfigItems.BaseConfigItem", true)!;
            assembly.GetType("LethalConfig.LethalConfigManager", true)!
                .GetMethod("AddConfigItem", new[] { baseType, typeof(Assembly) })!
                .Invoke(null, new[] { item, typeof(Plugin).Assembly });
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"Config setting registration failed: {ex.Message}"); }
    }

    private static object CreateMainMenuOptions(Assembly assembly)
    {
        var type = assembly.GetType("LethalConfig.ConfigItems.Options.BoolCheckBoxOptions", true)!;
        var options = Activator.CreateInstance(type)!;
        type.GetProperty("Name")!.SetValue(options, "物品贴图汉化");
        type.GetProperty("RequiresRestart")!.SetValue(options, false);
        var property = type.GetProperty("CanModifyCallback")!;
        var result = property.PropertyType.GetMethod("Invoke")!.ReturnType;
        var allowed = Expression.Call(typeof(ItemTextureSettings), nameof(ItemTextureSettings.IsMainMenu), null);
        var callback = Expression.Condition(allowed,
            Expression.Call(result, "True", null),
            Expression.Call(result, "False", null, Expression.Constant("请返回游戏主菜单修改物品贴图。")));
        property.SetValue(options, Expression.Lambda(property.PropertyType, callback).Compile());
        return options;
    }
}
