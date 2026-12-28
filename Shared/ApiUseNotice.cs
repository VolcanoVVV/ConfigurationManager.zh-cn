using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ConfigurationManagerZhCn
{
    internal sealed class ApiUseNotice
    {
        internal const string Text = "API 使用你提供的第三方账户与密钥，费用由你承担，以服务商账单为准。AI 也会判断混排和短名，保留原文或跳过也可能计费。失败不自动重发。预计 Token 用量仅供参考。已送达的请求即使取消、超时或未获得可用译文，也可能计费。请仅提交你有权发送的内容。依法应由你或服务商承担的费用、损失及法律责任，作者不承担。依法不得免除的责任仍由责任方承担。";
        private readonly string _path;
        private bool _accepted;

        internal ApiUseNotice(string workspace)
        {
            var identity = string.Join("\n", Environment.MachineName, Environment.UserDomainName, Environment.UserName, Text);
            using (var sha = SHA256.Create())
            {
                var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-", "");
                _path = Path.Combine(workspace, "api-notice-" + hash + ".accepted");
            }
        }

        internal bool Accepted => _accepted || File.Exists(_path);

        internal bool Remember()
        {
            _accepted = true;
            try
            {
                WebWorkbenchFiles.RequireUnlinkedPath(_path);
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (File.Open(_path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite)) { }
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
