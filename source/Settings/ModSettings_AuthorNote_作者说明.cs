using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 作者笔记设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 作者笔记缓存
        /// </summary>
        private List<MarkdownLine> cachedAuthorNote;
        /// <summary>
        /// 上次加载的语言
        /// </summary>
        private string lastLoadedLanguage;

        /// <summary>
        /// 绘制作者笔记设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoAuthorNoteSettings(Rect inRect)
        {
            if (cachedAuthorNote == null || lastLoadedLanguage != LanguageDatabase.activeLanguage.folderName)
            {
                LoadAuthorNote();
            }

            if (cachedAuthorNote != null)
            {
                MarkdownRenderer.Render(inRect, cachedAuthorNote, ref scrollPositionAuthor);
            }
        }

        /// <summary>
        /// 加载作者笔记
        /// </summary>
        private void LoadAuthorNote()
        {
            try
            {
                string langFolder = LanguageDatabase.activeLanguage.folderName;
                string modRoot = LoadedModManager.GetMod<Qing_Mod>().Content.RootDir;

                // 路径优先级：
                // 1. Languages/[Lang]/About/AuthorNote.md
                // 2. About/AuthorNote.md
                string path = Path.Combine(modRoot, "Languages", langFolder, "About", "AuthorNote.md");
                if (!File.Exists(path))
                {
                    path = Path.Combine(modRoot, "About", "AuthorNote.md");
                }

                if (File.Exists(path))
                {
                    string content = File.ReadAllText(path);
                    cachedAuthorNote = MarkdownRenderer.Parse(content);
                }
                else
                {
                    cachedAuthorNote = MarkdownRenderer.Parse("# Author Note Missing\nCould not find `AuthorNote.md` in Languages or About folder.");
                }
                lastLoadedLanguage = langFolder;
            }
            catch (Exception ex)
            {
                cachedAuthorNote = MarkdownRenderer.Parse($"# Error Loading Note\n{ex.Message}");
            }
        }
    }
}