using System.Reflection;

namespace SnapTools.App;

internal static class AppInfo
{
    /// <summary>Versión de Directory.Build.props ("1.0.0-alpha.1"), sin el identificador del commit que añade el SDK.</summary>
    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "?";
}
