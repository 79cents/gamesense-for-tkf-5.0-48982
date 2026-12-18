using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Common.Models.Logging;

namespace Gamesense.Server;

[Injectable(InjectionType.Singleton)]
public sealed class GamesenseServer(ISptLogger<GamesenseServer> logger, ModHelper modHelper) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        logger.Info(ServerInfo.LogTag + $"v{ServerInfo.Version} loaded, api={ServerInfo.ApiVersion}", null);
        CleanupLeftoverTempFiles();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 清掉上次写文件被打断时留下的 *.tmp.* 残渣（原子写是先写临时文件再替换，
    /// 进程被杀/写到一半失败时可能留下临时文件）。只删我们自己命名规则的文件。
    /// </summary>
    private void CleanupLeftoverTempFiles()
    {
        try
        {
            string dir;
            try { dir = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()); }
            catch { dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty; }
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;

            foreach (var file in Directory.GetFiles(dir, "*.tmp.*"))
            {
                try
                {
                    File.Delete(file);
                    logger.Info(ServerInfo.LogTag + $"removed leftover temp file: {System.IO.Path.GetFileName(file)}", null);
                }
                catch { /* 删不掉就算了，不影响功能 */ }
            }
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + "temp cleanup failed: " + ex.Message, null);
        }
    }
}