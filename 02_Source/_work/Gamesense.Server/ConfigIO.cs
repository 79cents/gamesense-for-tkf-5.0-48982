using System.Text;
using System.Text.Json;

namespace Gamesense.Server;

public static class ConfigIO
{
    public static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    /// <summary>
    /// 原子写文件：先写临时文件，再整体替换目标。
    /// 注意不要用 File.Replace —— 它内部要走 ReplaceFile，需要先删掉目标文件，
    /// 目标被杀软/索引器/别的进程短暂占用时会抛 IOException（"无法删除要被替换的文件"）。
    /// 这里改成 MoveFileEx(REPLACE_EXISTING) 覆盖 + 短退避重试，最后还有直写兜底。
    /// </summary>
    public static void WriteAtomicReplace(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var bytes = new UTF8Encoding(false).GetBytes(content);
        var tmp = path + ".tmp." + Guid.NewGuid().ToString("N");

        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }

            Exception? last = null;
            for (int attempt = 1; attempt <= 6; attempt++)
            {
                try
                {
                    File.Move(tmp, path, true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    last = ex;
                    Thread.Sleep(40 * attempt);
                }
            }

            // 兜底：临时文件始终挪不过去（被占用）就直接覆盖目标文件
            try
            {
                using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            catch (Exception ex)
            {
                var cause = last ?? ex;
                throw new IOException($"写入 {Path.GetFileName(path)} 失败：{cause.Message}", cause);
            }
        }
        finally
        {
            TryDelete(tmp);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* 临时文件删不掉不影响结果 */ }
    }
}