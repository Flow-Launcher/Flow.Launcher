using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Flow.Launcher.Plugin.SharedCommands;
using Flow.Launcher.Plugin.Explorer.Search;
using Flow.Launcher.Plugin.Explorer.Search.QuickAccessLinks;
using Flow.Launcher.Plugin.Explorer.Helper;
using Flow.Launcher.Plugin.Explorer.ViewModels;

namespace Flow.Launcher.Plugin.Explorer
{
    internal class ContextMenu : IContextMenu
    {
        private static readonly string ClassName = nameof(ContextMenu);

        private PluginInitContext Context { get; set; }

        private Settings Settings { get; set; }

        public ContextMenu(PluginInitContext context, Settings settings)
        {
            Context = context;
            Settings = settings;
        }

        public List<Result> LoadContextMenus(Result selectedResult)
        {
            var contextMenus = new List<Result>();
            if (selectedResult.ContextData is SearchResult record)
            {
                if (record.Type == ResultType.File && !string.IsNullOrEmpty(Settings.EditorPath))
                    contextMenus.Add(CreateOpenWithEditorResult(record, Settings.EditorPath));

                if ((record.Type == ResultType.Folder || record.Type == ResultType.Volume) && !string.IsNullOrEmpty(Settings.FolderEditorPath))
                    contextMenus.Add(CreateOpenWithEditorResult(record, Settings.FolderEditorPath));

                if (record.Type == ResultType.Folder)
                {
                    contextMenus.Add(CreateOpenWithShellResult(record));
                    if (record.WindowsIndexed)
                    {
                        contextMenus.Add(CreateAddToIndexSearchExclusionListResult(record));
                    }
                }

                contextMenus.Add(CreateOpenContainingFolderResult(record));

                if (record.Type == ResultType.File)
                {
                    contextMenus.Add(CreateOpenWithMenu(record));
                }

                if (record.WindowsIndexed)
                {
                    contextMenus.Add(CreateOpenWindowsIndexingOptions());
                }

                var icoPath = (record.Type == ResultType.File) ? Constants.FileImagePath : Constants.FolderImagePath;
                bool isFile = record.Type == ResultType.File;

                if (Settings.QuickAccessLinks.All(x => !x.Path.Equals(record.FullPath, StringComparison.OrdinalIgnoreCase)))
                {
                    contextMenus.Add(new Result
                    {
                        Title = Localize.plugin_explorer_add_to_quickaccess_title(),
                        SubTitle = Localize.plugin_explorer_add_to_quickaccess_subtitle(),
                        Action = (context) =>
                        {
                            Settings.QuickAccessLinks.Add(new AccessLink
                            {
                                Name = record.FullPath.GetPathName(),
                                Path = record.FullPath,
                                Type = record.Type
                            });

                            Context.API.ShowMsg(Localize.plugin_explorer_addfilefoldersuccess(),
                                Localize.plugin_explorer_addfilefoldersuccess_detail(),
                                Constants.ExplorerIconImageFullPath);

                            return true;
                        },
                        SubTitleToolTip = Localize.plugin_explorer_contextmenu_titletooltip(),
                        TitleToolTip = Localize.plugin_explorer_contextmenu_titletooltip(),
                        IcoPath = Constants.QuickAccessImagePath,
                        Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue718"),
                    });
                }
                else
                {
                    contextMenus.Add(new Result
                    {
                        Title = Localize.plugin_explorer_remove_from_quickaccess_title(),
                        SubTitle = Localize.plugin_explorer_remove_from_quickaccess_subtitle(),
                        Action = (context) =>
                        {
                            Settings.QuickAccessLinks.Remove(Settings.QuickAccessLinks.FirstOrDefault(x => string.Equals(x.Path, record.FullPath, StringComparison.OrdinalIgnoreCase)));

                            Context.API.ShowMsg(Localize.plugin_explorer_removefilefoldersuccess(),
                                Localize.plugin_explorer_removefilefoldersuccess_detail(),
                                Constants.ExplorerIconImageFullPath);

                            return true;
                        },
                        SubTitleToolTip = Localize.plugin_explorer_contextmenu_remove_titletooltip(),
                        TitleToolTip = Localize.plugin_explorer_contextmenu_remove_titletooltip(),
                        IcoPath = Constants.RemoveQuickAccessImagePath,
                        Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\uecc9")
                    });
                }

                contextMenus.Add(new Result
                {
                    Title = Localize.plugin_explorer_copypath(),
                    SubTitle = Localize.plugin_explorer_copypath_subtitle(),
                    Action = context =>
                    {
                        try
                        {
                            Context.API.CopyToClipboard(record.FullPath);
                            return true;
                        }
                        catch (Exception e)
                        {
                            LogException("Fail to set text in clipboard", e);
                            Context.API.ShowMsgError(Localize.plugin_explorer_fail_to_set_text());
                            return false;
                        }
                    },
                    IcoPath = Constants.CopyImagePath,
                    Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue8c8")
                });

                contextMenus.Add(new Result
                {
                    Title = Localize.plugin_explorer_copyname(),
                    SubTitle = Localize.plugin_explorer_copyname_subtitle(),
                    Action = context =>
                    {
                        try
                        {
                            Context.API.CopyToClipboard(Path.GetFileName(record.FullPath));
                            return true;
                        }
                        catch (Exception e)
                        {
                            LogException("Fail to set text in clipboard", e);
                            Context.API.ShowMsgError(Localize.plugin_explorer_fail_to_set_text());
                            return false;
                        }
                    },
                    IcoPath = Constants.CopyImagePath,
                    Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue8c8")
                });

                contextMenus.Add(new Result
                {
                    Title = Localize.plugin_explorer_copyfilefolder(),
                    SubTitle = isFile ? Localize.plugin_explorer_copyfile_subtitle(): Localize.plugin_explorer_copyfolder_subtitle(),
                    Action = context =>
                    {
                        try
                        {
                            Context.API.CopyToClipboard(record.FullPath, directCopy: true);
                            return true;
                        }
                        catch (Exception e)
                        {
                            LogException($"Fail to set file/folder in clipboard", e);
                            Context.API.ShowMsgError(Localize.plugin_explorer_fail_to_set_files());
                            return false;
                        }
                    },
                    IcoPath = icoPath,
                    Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\uf12b")
                });

                if (record.Type is ResultType.File or ResultType.Folder)
                    contextMenus.Add(CreateDeleteFileFolderResult(record, isFile));

                if (record.Type is not ResultType.Volume)
                {
                    contextMenus.Add(new Result()
                    {
                        Title = Localize.plugin_explorer_show_contextmenu_title(),
                        IcoPath = Constants.ShowContextMenuImagePath,
                        Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue700"),
                        Action = context =>
                        {
                            if (record.Type is ResultType.Volume)
                                return false;

                            ResultManager.ShowNativeContextMenu(record.FullPath, record.Type);

                            return false;
                        },
                    });
                }

                if (record.Type == ResultType.File && CanRunAsDifferentUser(record.FullPath))
                    contextMenus.Add(new Result
                    {
                        Title = Localize.plugin_explorer_runasdifferentuser(),
                        SubTitle = Localize.plugin_explorer_runasdifferentuser_subtitle(),
                        Action = (context) =>
                        {
                            try
                            {
                                _ = Task.Run(() => ShellCommand.RunAsDifferentUser(record.FullPath.SetProcessStartInfo()));
                            }
                            catch (FileNotFoundException e)
                            {
                                Context.API.ShowMsgError(
                                    Localize.plugin_explorer_plugin_name(),
                                    Localize.plugin_explorer_file_not_found(e.Message));
                                return false;
                            }

                            return true;
                        },
                        IcoPath = Constants.DifferentUserIconImagePath,
                        Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue748"),
                    });

                if (record.Type is ResultType.File or ResultType.Folder && Settings.ShowInlinedWindowsContextMenu)
                {
                    var includedItems = Settings
                        .WindowsContextMenuIncludedItems
                        .Replace("\r", "")
                        .Split("\n")
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .ToArray();
                    var excludedItems = Settings
                        .WindowsContextMenuExcludedItems
                        .Replace("\r", "")
                        .Split("\n")
                        .Where(v => !string.IsNullOrWhiteSpace(v))
                        .ToArray();
                    var menuItems = ShellContextMenuDisplayHelper
                        .GetContextMenuWithIcons(record.FullPath)
                        .Where(contextMenuItem =>
                            (includedItems.Length == 0 || includedItems.Any(filter =>
                                contextMenuItem.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)
                            )) &&
                            (excludedItems.Length == 0 || !excludedItems.Any(filter =>
                                contextMenuItem.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)
                            ))
                        );
                    foreach (var menuItem in menuItems)
                    {
                        contextMenus.Add(new Result
                        {
                            Title = menuItem.Label,
                            Icon = () => menuItem.Icon,
                            Action = context =>
                            {
                                ShellContextMenuDisplayHelper.ExecuteContextMenuItem(record.FullPath, menuItem.CommandId);
                                return true;
                            }
                        });
                    }
                }
            }

            return contextMenus;
        }

        /// <summary>
        /// Creates the context menu result for deleting or recycling a file or folder.
        /// </summary>
        private Result CreateDeleteFileFolderResult(SearchResult record, bool isFile)
        {
            return new Result
            {
                Title = Localize.plugin_explorer_deletefilefolder(),
                SubTitle = Settings.DeleteToRecycleBin
                    ? Localize.plugin_explorer_move_to_recycle_bin_subtitle()
                    : isFile ? Localize.plugin_explorer_deletefile_subtitle() : Localize.plugin_explorer_deletefolder_subtitle(),
                Action = context =>
                {
                    var deleteToRecycleBin = Settings.DeleteToRecycleBin;
                    var confirmBeforeDeleting = Settings.ConfirmBeforeDeleting;
                    var recycleBinFallback = Settings.RecycleBinFallback;

                    try
                    {
                        if (confirmBeforeDeleting && Context.API.ShowMsgBox(
                                deleteToRecycleBin
                                    ? Localize.plugin_explorer_move_to_recycle_bin_confirmation(record.FullPath)
                                    : Localize.plugin_explorer_delete_folder_link(record.FullPath),
                                Localize.plugin_explorer_deletefilefolder(),
                                MessageBoxButton.OKCancel,
                                MessageBoxImage.Warning)
                            == MessageBoxResult.Cancel)
                            return false;

                        var movedToRecycleBin = deleteToRecycleBin;
                        if (deleteToRecycleBin)
                        {
                            try
                            {
                                record.FullPath.MoveToRecycleBin();
                            }
                            catch (NotSupportedException)
                            {
                                if (recycleBinFallback == Settings.RecycleBinFallbackOption.Ask &&
                                    Context.API.ShowMsgBox(
                                        Localize.plugin_explorer_move_to_recycle_bin_not_supported_confirm_permanent_delete(record.FullPath),
                                        Localize.plugin_explorer_deletefilefolder(),
                                        MessageBoxButton.OKCancel,
                                        MessageBoxImage.Warning)
                                    == MessageBoxResult.Cancel)
                                    return false;

                                DeletePermanently(record.FullPath, isFile);
                                movedToRecycleBin = false;
                            }
                        }
                        else
                        {
                            DeletePermanently(record.FullPath, isFile);
                        }

                        _ = Task.Run(() =>
                        {
                            Context.API.ShowMsg(
                                movedToRecycleBin
                                    ? Localize.plugin_explorer_move_to_recycle_bin_success()
                                    : Localize.plugin_explorer_deletefilefoldersuccess(),
                                movedToRecycleBin
                                    ? Localize.plugin_explorer_move_to_recycle_bin_success_detail(record.FullPath)
                                    : Localize.plugin_explorer_deletefilefoldersuccess_detail(record.FullPath),
                                Constants.ExplorerIconImageFullPath);
                        });
                    }
                    catch (OperationCanceledException)
                    {
                        return false;
                    }
                    catch (Exception e)
                    {
                        LogException($"Fail to delete {record.FullPath}", e);
                        Context.API.ShowMsgError(Localize.plugin_explorer_fail_to_delete(record.FullPath));
                        return false;
                    }

                    return true;
                },
                IcoPath = Constants.DeleteFileFolderImagePath,
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue74d")
            };
        }

        private static void DeletePermanently(string fullPath, bool isFile)
        {
            if (isFile)
                File.Delete(fullPath);
            else
                Directory.Delete(fullPath, true);
        }

        private Result CreateOpenContainingFolderResult(SearchResult record)
        {
            return new Result
            {
                Title = Localize.plugin_explorer_opencontainingfolder(),
                SubTitle = Localize.plugin_explorer_opencontainingfolder_subtitle(),
                Action = context =>
                {
                    try
                    {
                        Context.API.OpenDirectory(Path.GetDirectoryName(record.FullPath), record.FullPath);
                    }
                    catch (Exception e)
                    {
                        LogException($"Fail to open file at {record.FullPath}", e);
                        Context.API.ShowMsgError(Localize.plugin_explorer_fail_to_open(record.FullPath));
                        return false;
                    }

                    return true;
                },
                IcoPath = Constants.FolderImagePath,
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue838")
            };
        }

        private Result CreateOpenWithEditorResult(SearchResult record, string editorPath)
        {
            var name = $"{Localize.plugin_explorer_openwitheditor()} {Path.GetFileNameWithoutExtension(editorPath)}";

            return new Result
            {
                Title = name,
                Action = context =>
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo()
                        {
                            FileName = editorPath,
                            ArgumentList = { record.FullPath }
                        });
                        return true;
                    }
                    catch (Exception e)
                    {
                        var message = Localize.plugin_explorer_openwitheditor_error(record.FullPath, Path.GetFileNameWithoutExtension(editorPath), editorPath);
                        LogException(message, e);
                        Context.API.ShowMsgError(message);
                        return false;
                    }
                },
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue70f"),
                IcoPath = Constants.FileImagePath
            };
        }

        private Result CreateOpenWithShellResult(SearchResult record)
        {
            string shellPath = Settings.ShellPath;

            var name = $"{Localize.plugin_explorer_openwithshell()} {Path.GetFileNameWithoutExtension(shellPath)}";

            return new Result
            {
                Title = name,
                Action = context =>
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo()
                        {
                            FileName = shellPath, WorkingDirectory = record.FullPath
                        });
                        return true;
                    }
                    catch (Exception e)
                    {
                        var message = Localize.plugin_explorer_openwithshell_error(record.FullPath, Path.GetFileNameWithoutExtension(shellPath), shellPath);
                        LogException(message, e);
                        Context.API.ShowMsgError(message);
                        return false;
                    }
                },
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue756"),
                IcoPath = Constants.FolderImagePath
            };
        }

        private Result CreateAddToIndexSearchExclusionListResult(SearchResult record)
        {
            return new Result
            {
                Title = Localize.plugin_explorer_excludefromindexsearch(),
                SubTitle = Localize.plugin_explorer_path()+ " " + record.FullPath,
                Action = c_ =>
                {
                    if (!Settings.IndexSearchExcludedSubdirectoryPaths.Any(x => string.Equals(x.Path, record.FullPath, StringComparison.OrdinalIgnoreCase)))
                        Settings.IndexSearchExcludedSubdirectoryPaths.Add(new AccessLink
                        {
                            Path = record.FullPath
                        });

                    _ = Task.Run(() =>
                    {
                        Context.API.ShowMsg(Localize.plugin_explorer_excludedfromindexsearch_msg(),
                            Localize.plugin_explorer_path()+
                            " " + record.FullPath, Constants.ExplorerIconImageFullPath);

                        // so the new path can be persisted to storage and not wait till next ViewModel save.
                        Context.API.SaveAppAllSettings();
                    });

                    return false;
                },
                IcoPath = Constants.ExcludeFromIndexImagePath,
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\uf140"),
            };
        }

        private Result CreateOpenWindowsIndexingOptions()
        {
            return new Result
            {
                Title = Localize.plugin_explorer_openindexingoptions(),
                SubTitle = Localize.plugin_explorer_openindexingoptions_subtitle(),
                Action = context =>
                {
                    try
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = "control.exe",
                            UseShellExecute = true,
                            Arguments = "srchadmin.dll"
                        };

                        Process.Start(psi);
                        return true;
                    }
                    catch (Exception e)
                    {
                        var message = Localize.plugin_explorer_openindexingoptions_errormsg();
                        LogException(message, e);
                        Context.API.ShowMsgError(message);
                        return false;
                    }
                },
                IcoPath = Constants.IndexingOptionsIconImagePath,
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue773"),
            };
        }

        private static Result CreateOpenWithMenu(SearchResult record)
        {
            return new Result
            {
                Title = Localize.plugin_explorer_openwith(),
                SubTitle = Localize.plugin_explorer_openwith_subtitle(),
                Action = context =>
                {
                    Process.Start("rundll32.exe", $"{Path.Combine(Environment.SystemDirectory, "shell32.dll")},OpenAs_RunDLL {record.FullPath}");
                    return true;
                },
                IcoPath = Constants.ShowContextMenuImagePath,
                Glyph = new GlyphInfo(FontFamily: "/Resources/#Segoe Fluent Icons", Glyph: "\ue7ac"),
            };
        }

        private void LogException(string message, Exception e)
        {
            Context.API.LogException(ClassName, message, e);
        }

        private static bool CanRunAsDifferentUser(string path)
        {
            return Path.GetExtension(path) switch
            {
                ".exe" or ".bat" or ".msi" => true,
                _ => false,
            };
        }
    }
}
