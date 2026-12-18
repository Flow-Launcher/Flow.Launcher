using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Flow.Launcher.Plugin.SharedCommands
{
    /// <summary>
    /// Contains methods to open a search in a new browser window or tab.
    /// </summary>
    public static class SearchWeb
    {
        private static string GetDefaultBrowserPath()
        {
            var name = string.Empty;
            try
            {
                // Updating your default browser in Windows updates the following registry
                using var regDefaultLatest = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\Shell\\Associations\\UrlAssociations\\http\\UserChoiceLatest\\ProgId", false);
                var stringDefault = regDefaultLatest?.GetValue("ProgId");

                if (stringDefault is null)
                {
                    // If the above registry key is not found, we will fallback to the older registry key which is used in Windows 10 and earlier versions of Windows 11
                    using var regDefault = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\Shell\\Associations\\UrlAssociations\\http\\UserChoice", false);
                    stringDefault = regDefault.GetValue("ProgId");
                }

                using var regKey = Registry.ClassesRoot.OpenSubKey(stringDefault + "\\shell\\open\\command", false);
                name = regKey.GetValue(null).ToString().ToLower().Replace("\"", "");

                if (!name.EndsWith("exe"))
                    name = name[..(name.LastIndexOf(".exe") + 4)];
            }
            catch
            {
                return string.Empty;
            }

            return name;
        }

        /// <summary> 
        /// Opens search in a new browser. If no browser path is passed in then Chrome is used. 
        /// Leave browser path blank to use Chrome.
        /// </summary>
        public static void OpenInBrowserWindow(this string url, string browserPath = "", bool inPrivate = false, string privateArg = "", string extraArgs = "")
        {
            browserPath = string.IsNullOrEmpty(browserPath) ? GetDefaultBrowserPath() : browserPath;

            var browserExecutableName = browserPath?
                .Split(new[]
                {
                    Path.DirectorySeparatorChar
                }, StringSplitOptions.None)
                .Last();

            var browser = string.IsNullOrEmpty(browserExecutableName) ? "chrome" : browserPath;

            // Internet Explorer will open url in new browser window, and does not take the --new-window parameter
            var browserArguments = BuildBrowserWindowArguments(url, browserExecutableName, inPrivate, privateArg, extraArgs);

            var psi = new ProcessStartInfo
            {
                FileName = browser,
                Arguments = browserArguments,
                UseShellExecute = true
            };

            try
            {
                Process.Start(psi)?.Dispose();
            }
            // This error may be thrown if browser path is incorrect
            catch (Win32Exception)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch
                {
                    throw; // Re-throw the exception if we cannot open the URL in the default browser
                }
            }
        }

        /// <summary> 
        /// Opens search as a tab in the default browser chosen in Windows settings.
        /// </summary>
        public static void OpenInBrowserTab(this string url, string browserPath = "", bool inPrivate = false, string privateArg = "", string extraArgs = "")
        {
            browserPath = string.IsNullOrEmpty(browserPath) ? GetDefaultBrowserPath() : browserPath;

            var psi = new ProcessStartInfo()
            {
                UseShellExecute = true
            };
            try
            {
                if (!string.IsNullOrEmpty(browserPath))
                {
                    psi.FileName = browserPath;
                    psi.Arguments = BuildBrowserTabArguments(url, inPrivate, privateArg, extraArgs);
                }
                else
                {
                    FormatUrlArgument(url);
                    psi.FileName = url;
                }

                Process.Start(psi)?.Dispose();
            }
            // This error may be thrown if browser path is incorrect
            catch (Win32Exception)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch
                {
                    throw; // Re-throw the exception if we cannot open the URL in the default browser
                }
            }
        }

        internal static string BuildBrowserWindowArguments(
            string url,
            string browserExecutableName,
            bool inPrivate = false,
            string privateArg = "",
            string extraArgs = "")
        {
            var prefix = (browserExecutableName == "iexplore.exe" ? "" : "--new-window ")
                         + (inPrivate ? $"{privateArg} " : "")
                         + (string.IsNullOrWhiteSpace(extraArgs) ? "" : $"{extraArgs} ");
            return prefix + FormatUrlArgument(url);
        }

        internal static string BuildBrowserTabArguments(
            string url,
            bool inPrivate = false,
            string privateArg = "",
            string extraArgs = "")
        {
            var prefix = (inPrivate ? $"{privateArg} " : "")
                         + (string.IsNullOrWhiteSpace(extraArgs) ? "" : $"{extraArgs} ");
            return prefix + FormatUrlArgument(url);
        }

        internal static string FormatUrlArgument(string url)
        {
            if (url is not null && url.Any(char.IsControl))
                throw new ArgumentException("URL contains invalid control characters.", nameof(url));

            if (string.IsNullOrWhiteSpace(url))
                return string.Empty;

            var trimmed = url.Trim();
            if (trimmed.StartsWith('-'))
                throw new ArgumentException("URL cannot start with '-'.", nameof(url));

            // Encode quotes so Windows argv parsing cannot close the quoted URL early,
            // and double trailing backslashes so they do not escape the closing quote.
            var safeUrl = trimmed.Replace("\"", "%22");
            var trailingBackslashes = 0;
            for (var i = safeUrl.Length - 1; i >= 0 && safeUrl[i] == '\\'; i--)
            {
                trailingBackslashes++;
            }

            if (trailingBackslashes > 0)
            {
                safeUrl += new string('\\', trailingBackslashes);
            }

            return $"\"{safeUrl}\"";
        }
    }
}
