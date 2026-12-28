using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;

namespace ConfigurationManagerZhCn
{
    internal static class FileLocationOpener
    {
        internal static string ServerPathTooltip(string relativePath)
        {
            string resolved;
            return TryResolveServerTranslation(relativePath, out resolved)
                ? "在资源管理器中定位：" + resolved
                : "服务端相对路径：" + ServerTranslationPath(relativePath) + "。远程 Fika 客户端无法打开服务器主机上的文件。";
        }

        internal static void OpenServerTranslation(string relativePath)
        {
            string path;
            if (!TryResolveServerTranslation(relativePath, out path))
                throw new FileNotFoundException("本机未找到对应译文。请让服务端管理员在主机上打开：" + ServerTranslationPath(relativePath));
            Open(path);
        }

        internal static void OpenLocalServerKeyLocation()
        {
            if (ServerTranslationFeature.CurrentServerAddress?.IsLoopback != true)
                throw new InvalidOperationException("请在运行 SPT 服务端的电脑上查找密钥。");
            var matches = ServerModFolders().Select(path => Path.Combine(path, "workbench-admin.jsonc"))
                .Where(File.Exists).Take(2).ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException("未能在当前游戏目录定位唯一的密钥文件，请按说明查看正在运行的服务端目录。");
            Open(matches[0]);
        }

        internal static void Open(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("文件路径为空。", "path");
            var full = Path.GetFullPath(path);
            if (!File.Exists(full) && !Directory.Exists(full))
                throw new FileNotFoundException("文件不存在：" + full);
            var argument = File.Exists(full) ? "/select,\"" + full + "\"" : "\"" + full + "\"";
            Process.Start(new ProcessStartInfo("explorer.exe", argument) { UseShellExecute = true });
        }

        private static string ServerTranslationPath(string relativePath)
        {
            var path = (relativePath ?? "").Replace('\\', '/');
            return path.StartsWith("@legacy/", StringComparison.Ordinal)
                ? "db/locales/ch/" + path.Substring("@legacy/".Length)
                : "translations/ch/" + path;
        }

        internal static bool TryResolveServerTranslation(string relativePath, out string resolved)
        {
            resolved = null;
            var path = (relativePath ?? "").Replace('\\', '/');
            if (path.Split('/').Any(part => string.IsNullOrWhiteSpace(part) || part.EndsWith(".", StringComparison.Ordinal)
                || part.EndsWith(" ", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                return false;
            var target = ServerTranslationPath(path);
            foreach (var mod in ServerModFolders())
            {
                try
                {
                    var candidate = Path.GetFullPath(Path.Combine(mod, target));
                    // Old servers reported unprefixed paths under db/locales/ch only.
                    if (!File.Exists(candidate) && !path.StartsWith("@legacy/", StringComparison.Ordinal))
                        candidate = Path.GetFullPath(Path.Combine(mod, "db", "locales", "ch", path));
                    if (!File.Exists(candidate)) continue;
                    WebWorkbenchFiles.RequireUnlinkedPath(candidate);
                    resolved = candidate;
                    return true;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return false;
        }

        private static IEnumerable<string> ServerModFolders()
        {
            var gameRoot = Paths.GameRootPath;
            foreach (var runtime in new[] { "SPT_Runtime", "SPT", "" })
            {
                var mods = Path.Combine(gameRoot, runtime, "user", "mods");
                if (!Directory.Exists(mods)) continue;
                foreach (var mod in Directory.GetDirectories(mods))
                    if (File.Exists(Path.Combine(mod, "SimpleTranslatorCS.dll"))) yield return mod;
            }
        }
    }
}
