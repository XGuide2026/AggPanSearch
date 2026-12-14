using System;
using System.Globalization;
using System.IO;

namespace AggPanSearch.Util
{
    /// <summary>
    /// UserConfig.json 的统一存储入口（后台「接口设置 / 网盘Cookie设置」等写入的覆盖配置）。
    /// - 路径配置项 UserConfig:FilePath 放在 appsettings.*.json（不放在 UserConfig.json 自身，避免加载链循环依赖）；
    /// - 配置留空时回退站点根目录 {ContentRootPath}/UserConfig.json，完全兼容旧版行为；
    /// - EnsureMigrated() 把旧位置的配置数据一次性搬到新路径（幂等、失败静默记日志），避免明文 ApiKey/Cookie 滞留站点目录。
    /// </summary>
    public static class UserConfigStore
    {
        private const string ConfigKey = "UserConfig:FilePath";
        private const string DefaultFileName = "UserConfig.json";

        /// <summary>
        /// 获取 UserConfig.json 的绝对路径：配置项 UserConfig:FilePath 优先（空白视为未配置），
        /// 未配置时回退 {ContentRootPath}/UserConfig.json。
        /// </summary>
        public static string GetFilePath()
        {
            string configured = GlobalContext.Configuration?[ConfigKey]?.Trim();
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return Path.GetFullPath(configured);
            }
            return GetDefaultFilePath();
        }

        /// <summary>
        /// 幂等迁移：目标路径与默认路径相同则跳过；目标文件不存在且默认路径存在时，
        /// 复制默认路径文件到目标路径并删除原文件（复制失败不删原文件，保证数据不丢）。
        /// 任一步失败仅记录日志，不抛异常、不阻塞保存流程。
        /// </summary>
        public static void EnsureMigrated()
        {
            string target = GetFilePath();
            string source = GetDefaultFilePath();
            if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            try
            {
                if (File.Exists(source) && !File.Exists(target))
                {
                    string dir = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    File.Copy(source, target, false);
                    LogHelper.Info("UserConfigStore：用户配置已迁移 " + source + " -> " + target);
                    File.Delete(source);
                }
            }
            catch (Exception ex)
            {
                LogHelper.Error(string.Format(CultureInfo.InvariantCulture,
                    "UserConfigStore：用户配置迁移失败，已保留旧文件。source=[{0}] target=[{1}]", source, target), ex);
            }
        }

        private static string GetDefaultFilePath()
        {
            return Path.Combine(GlobalContext.HostingEnvironment.ContentRootPath, DefaultFileName);
        }
    }
}