using System.IO;

namespace Zipora.Services;

/// <summary>
/// 右键「压缩为 xxx.zip / xxx.7z」的输出位置与命名规则（与菜单标题保持一致）：
/// 单个项目用自身名称，多选时用第一个项目所在文件夹名；同目录已有同名包时自动加序号。
/// </summary>
public static class ExplorerCompressPlan
{
    public static string ResolveOutputPath(IReadOnlyList<string> sources, string format)
    {
        if (sources.Count == 0) throw new ArgumentException("没有可压缩的项目。", nameof(sources));

        string first = TrimTrailingSeparators(sources[0]);
        string? parent = Path.GetDirectoryName(first);
        if (string.IsNullOrEmpty(parent))
            parent = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        string stem = sources.Count == 1
            ? (Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first))
            : Path.GetFileName(parent);
        if (string.IsNullOrWhiteSpace(stem)) stem = "压缩包";

        string extension = format == "zip" ? ".zip" : ".7z";
        return ArchiveOutputPath.FindAvailablePath(Path.Combine(parent, stem + extension), extension);
    }

    private static string TrimTrailingSeparators(string path)
    {
        if (path.Length <= 3) return path;
        return path.TrimEnd('\\', '/');
    }
}
