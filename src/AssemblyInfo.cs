using System.Reflection;

#if GLB_VIEWER
[assembly: AssemblyTitle("KI GLB Viewer")]
[assembly: AssemblyProduct("KI GLB Viewer")]
#else
[assembly: AssemblyTitle("KI Viewer")]
[assembly: AssemblyProduct("KI Viewer")]
#endif
[assembly: AssemblyVersion(KIViewer.ReleaseInfo.Version)]
[assembly: AssemblyFileVersion(KIViewer.ReleaseInfo.Version + ".0.0")]
[assembly: AssemblyInformationalVersion(KIViewer.ReleaseInfo.Version)]

namespace KIViewer
{
    internal static class ReleaseInfo
    {
        internal const string Version = "1.0";
    }
}
