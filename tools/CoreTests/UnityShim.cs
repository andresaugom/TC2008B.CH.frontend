using System.IO;

// The EditMode tests read fixtures through UnityEngine.Application.dataPath. This shim lets them run
// under plain dotnet; inside Unity the real class is used (this file is not part of the Unity project).
namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(object message) => System.Console.Error.WriteLine("[warning] " + message);
    }

    public static class Application
    {
        public static string dataPath =>
            Path.GetFullPath(Path.Combine(System.AppContext.BaseDirectory, "../../../../../UnityProject/Assets"));
    }
}
