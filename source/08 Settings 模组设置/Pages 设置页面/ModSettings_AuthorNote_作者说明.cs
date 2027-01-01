using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Verse;

namespace QING_Traits
{
    /// <summary>
    /// 关于模组设置页面模块
    /// </summary>
    public partial class Qing_Mod
    {
        /// <summary>
        /// 关于模组缓存
        /// </summary>
        private List<MarkdownLine> cachedAuthorNote;
        /// <summary>
        /// 上次加载的语言
        /// </summary>
        private string lastLoadedLanguage;

        /// <summary>
        /// 绘制关于模组设置页面
        /// </summary>
        /// <param name="inRect">绘制区域</param>
        private void DoAuthorNoteSettings(Rect inRect)
        {
            Rect button = new(inRect.x, inRect.y, inRect.width, QingTheme.RowH);
            if (QingUIControls.Button(button, "QING_Settings_OpenManual".Translate(), primary: true)
                && Find.WindowStack.WindowOfType<Window_GlossaryBook>() == null)
            {
                Find.WindowStack.Add(new Window_GlossaryBook());
            }

            inRect.yMin = button.yMax + QingTheme.GapS;
            if (inRect.height <= 0f) return;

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
        /// 加载关于模组
        /// </summary>
        private void LoadAuthorNote()
        {
            try
            {
                string langFolder = LanguageDatabase.activeLanguage.folderName;
                string modRoot = LoadedModManager.GetMod<Qing_Mod>().Content.RootDir;

                // 未翻译的语言回退到新版中文页，根目录的旧说明留给 1.6。
                string languages = Path.Combine(modRoot, "1.7", "Languages");
                string path = Path.Combine(languages, langFolder, "About", "AuthorNote.md");
                if (!File.Exists(path))
                {
                    path = Path.Combine(languages, "ChineseSimplified (简体中文)", "About", "AuthorNote.md");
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