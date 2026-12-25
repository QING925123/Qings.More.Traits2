using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 【公告已读状态】
    ///
    /// 存在哪：
    ///   `<ConfigFolderPath>/Qing_MoreTraits/NoticesRead.txt`
    ///
    /// 为什么存配置目录而不是存档：
    ///   公告是「模组作者对玩家说的话」，跟具体哪个殖民地无关。
    ///   存进存档的话，玩家开新档就要重看一遍所有历史更新 —— 那是骚扰。
    ///
    /// 为什么用纯文本而不是 JSON：
    ///   数据只有「一串 id」，一行一个，人眼可读、可手工编辑、
    ///   出错时不会因为一个括号让整份状态失效。引入序列化库为这点数据不值得。
    ///
    /// 格式：
    /// ```
    /// # QING More Traits notices read-state v1
    /// 2.7.updatelog
    /// 2.6.1.updatelog
    /// ```
    ///   `#` 开头是注释行，忽略。
    /// </summary>
    internal static class NoticeReadState
    {
        /// <summary>版本标记行。将来改格式时靠它识别并迁移。</summary>
        private const string HeaderLine = "# QING More Traits notices read-state v1";

        /// <summary>文件名</summary>
        private const string FileName = "NoticesRead.txt";

        /// <summary>所在子目录（避免把 mod 文件直接摊在 Config 根目录）</summary>
        private const string SubFolder = "Qing_MoreTraits";

        /// <summary>已读 id 集合</summary>
        private static readonly HashSet<string> readIds = new(StringComparer.Ordinal);

        /// <summary>是否已从磁盘装载过</summary>
        private static bool loaded;

        /// <summary>磁盘内容是否与内存不一致（决定退出时要不要写）</summary>
        private static bool dirty;

        /// <summary>完整文件路径。取不到配置目录时返回 null。</summary>
        private static string FilePath
        {
            get
            {
                try
                {
                    string configRoot = GenFilePaths.ConfigFolderPath;
                    if (string.IsNullOrEmpty(configRoot)) return null;
                    return Path.Combine(configRoot, SubFolder, FileName);
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>确保已从磁盘装载（幂等）</summary>
        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;

            try
            {
                string path = FilePath;
                if (path == null || !File.Exists(path)) return;

                foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0) continue;
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue;
                    readIds.Add(line);
                }
            }
            catch (Exception ex)
            {
                // 读失败不该阻断任何事 —— 最坏结果是玩家重看一遍公告
                LogUtil.Warning("[QING Notices] 读取已读状态失败：" + ex.Message);
            }
        }

        /// <summary>该公告是否已读</summary>
        public static bool IsRead(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            EnsureLoaded();
            return readIds.Contains(id);
        }

        /// <summary>标记为已读（只在状态真的变化时置脏）</summary>
        public static void MarkRead(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            EnsureLoaded();
            if (readIds.Add(id)) dirty = true;
        }

        /// <summary>把当前所有已读 id 一次性标记（用于「全部标为已读」）</summary>
        public static void MarkAllRead(IEnumerable<NoticeEntry> entries)
        {
            if (entries == null) return;
            EnsureLoaded();
            foreach (NoticeEntry entry in entries)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Id)) continue;
                if (readIds.Add(entry.Id)) dirty = true;
            }
        }

        /// <summary>
        /// 首次见面处理：把「除最新一条以外的全部公告」标记为已读。
        ///
        /// 为什么需要这个：
        ///   老玩家装上新版本时，不该被 30 条历史更新糊一脸。
        ///   只留最新一条，其余静默标读。
        ///   判断「首次见面」的依据是「已读集合为空」——
        ///   玩家手工清空文件后会重走一次，这也是合理的。
        /// </summary>
        public static void MarkFirstSeen(IReadOnlyList<NoticeEntry> sortedEntries)
        {
            if (sortedEntries == null || sortedEntries.Count == 0) return;
            EnsureLoaded();
            if (readIds.Count > 0) return; // 不是首次

            for (int i = 1; i < sortedEntries.Count; i++)
            {
                string id = sortedEntries[i]?.Id;
                if (!string.IsNullOrEmpty(id) && readIds.Add(id)) dirty = true;
            }
        }

        /// <summary>把内存状态写回磁盘。只在脏的时候真的写。</summary>
        public static void Flush()
        {
            if (!dirty) return;

            string path = FilePath;
            if (path == null) return;

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var sb = new StringBuilder();
                sb.AppendLine(HeaderLine);
                foreach (string id in readIds)
                {
                    sb.AppendLine(id);
                }

                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                dirty = false;
            }
            catch (Exception ex)
            {
                // 写失败也不抛：磁盘只读、权限不足都是玩家环境问题，
                // 让它安静地记一条日志，不要变成每帧重复报错。
                LogUtil.Warning("[QING Notices] 写入已读状态失败：" + ex.Message);
            }
        }

        /// <summary>清空全部已读状态（设置页「重置公告」按钮用）</summary>
        public static void ClearAll()
        {
            EnsureLoaded();
            readIds.Clear();
            dirty = true;
        }
    }
}
