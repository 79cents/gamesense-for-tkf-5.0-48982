using System;
using System.Reflection;
using UnityEngine;

namespace Gamesense.UI
{
    /// <summary>
    /// 客户端 → Gamesense 服务端（可选 mod）的请求桥。
    /// 通过 SPTushonka.Common.Http.RequestHandler 发标准 SPT 路由请求（自带 zlib+shuffle 协议）。
    /// 服务端 mod 不存在时只返回失败，不抛异常、不影响客户端其它功能。
    /// </summary>
    public static class GsServerClient
    {
        static bool _inited;
        static MethodInfo _postJson;

        public static bool Post(string path, string json, out string response, out string error)
        {
            response = null;
            error = null;
            if (!_inited) Init();
            if (_postJson == null)
            {
                // 没找到请求器 = 客户端环境不对，按「未连接服务端」处理（error 保持 null）
                error = null;
                return false;
            }
            try
            {
                var result = _postJson.Invoke(null, new object[] { path, json ?? "{}" });
                response = result as string;
                return true;
            }
            catch (TargetInvocationException tie)
            {
                var inner = tie.InnerException ?? tie;
                error = inner.GetType().Name + ": " + inner.Message;
                Debug.LogWarning("[Gamesense] Server request failed (" + path + "): " + error);
                return false;
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                Debug.LogWarning("[Gamesense] Server request failed (" + path + "): " + error);
                return false;
            }
        }

        static void Init()
        {
            _inited = true;
            try
            {
                Type t = null;
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var a = asms[i];
                    if (a == null) continue;
                    string n = null;
                    try { n = a.GetName().Name; } catch { }
                    if (n != "SPTushonka.Common") continue;
                    t = a.GetType("SPTushonka.Common.Http.RequestHandler", false);
                    if (t != null) break;
                }
                if (t == null)
                    t = Type.GetType("SPTushonka.Common.Http.RequestHandler, SPTushonka.Common", false);
                if (t == null)
                {
                    Debug.LogWarning("[Gamesense] 未找到 SPTushonka.Common.Http.RequestHandler");
                    return;
                }
                _postJson = t.GetMethod("PostJson", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(string), typeof(string) }, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 解析 SPTushonka 请求器失败：" + e.Message);
            }
        }

        public static string MissingModMessage()
        {
            return GsI18n.IsZh
                ? "未连接 Gamesense 服务端：请把 Gamesense.Server.dll 放到 SPT_Runtime\\user\\mods\\Gamesense\\ 并重启服务端"
                : "Gamesense server not connected: place Gamesense.Server.dll in SPT_Runtime\\user\\mods\\Gamesense\\ and restart the server";
        }

        /// <summary>
        /// 把底层异常翻成人话。error 为空说明根本没找到请求器（没装 mod），
        /// 其余情况是服务端真的回了错误，不能都说成「未连接服务端」。
        /// </summary>
        public static string Describe(string error)
        {
            if (string.IsNullOrEmpty(error)) return MissingModMessage();

            string e = error;
            if (e.IndexOf("InternalServerError", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.IndexOf("500", StringComparison.Ordinal) >= 0)
            {
                return GsI18n.IsZh
                    ? "服务端内部错误：详情看 SPT 服务端控制台的报错"
                    : "Server internal error: see the SPT server console for details";
            }
            if (e.IndexOf("NotFound", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.IndexOf("404", StringComparison.Ordinal) >= 0)
            {
                return GsI18n.IsZh
                    ? "服务端没有这个接口：换新版 Gamesense.Server.dll 后重启服务端"
                    : "Server is missing this route: update Gamesense.Server.dll and restart";
            }
            if (e.IndexOf("Connection", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.IndexOf("refused", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.IndexOf("network", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return GsI18n.IsZh
                    ? "连不上服务端（可能已关闭，或网络不通）"
                    : "Cannot reach the server (it may be closed, or the network is down)";
            }
            return (GsI18n.IsZh ? "请求失败：" : "Request failed: ") + e;
        }
    }
}