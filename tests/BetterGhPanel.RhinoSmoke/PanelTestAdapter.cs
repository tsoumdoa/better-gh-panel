using System.Reflection;

// The .gha is loaded separately, so the fixtures reach its members by reflection.
internal static class PanelTestAdapter
{
    internal const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    internal const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    internal static T PropertyValue<T>(object target, string name) => (T)target.GetType().GetProperty(name, AnyInstance)!.GetValue(target)!;
    internal static T FieldValue<T>(object target, string name) => (T)target.GetType().GetField(name, AnyInstance)!.GetValue(target)!;
    internal static object? Call(object target, string name, params object?[] args) => target.GetType().GetMethod(name, AnyInstance)!.Invoke(target, args);
    internal static object? CallStatic(Assembly assembly, string type, string name, params object?[] args) =>
        assembly.GetType("BetterGhPanel.Runtime." + type, true)!.GetMethod(name, AnyStatic)!.Invoke(null, args);
}
