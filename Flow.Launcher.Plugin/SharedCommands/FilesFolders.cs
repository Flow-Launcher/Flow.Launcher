using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

#pragma warning disable IDE0005
using System.Windows;
#pragma warning restore IDE0005

namespace Flow.Launcher.Plugin.SharedCommands
{
    /// <summary>
    /// Commands that are useful to run on files... and folders!
    /// </summary>
    public static class FilesFolders
    {
        private const string FileExplorerProgramName = "explorer";

        /// <summary>
        /// Copies the folder and all of its files and folders 
        /// including subfolders to the target location
        /// </summary>
        /// <param name="sourcePath"></param>
        /// <param name="targetPath"></param>
        /// <param name="messageBoxExShow"></param>
        public static void CopyAll(this string sourcePath, string targetPath, Func<string, MessageBoxResult> messageBoxExShow = null)
        {
            // Get the subdirectories for the specified directory.
            DirectoryInfo dir = new DirectoryInfo(sourcePath);

            if (!dir.Exists)
            {
                throw new DirectoryNotFoundException(
                    "Source directory does not exist or could not be found: "
                    + sourcePath);
            }

            try
            {
                DirectoryInfo[] dirs = dir.GetDirectories();
                // If the destination directory doesn't exist, create it.
                if (!Directory.Exists(targetPath))
                {
                    Directory.CreateDirectory(targetPath);
                }

                // Get the files in the directory and copy them to the new location.
                FileInfo[] files = dir.GetFiles();
                foreach (FileInfo file in files)
                {
                    string temppath = Path.Combine(targetPath, file.Name);
                    file.CopyTo(temppath, false);
                }

                // Recursively copy subdirectories by calling itself on each subdirectory until there are no more to copy
                foreach (DirectoryInfo subdir in dirs)
                {
                    string temppath = Path.Combine(targetPath, subdir.Name);
                    CopyAll(subdir.FullName, temppath, messageBoxExShow);
                }
            }
            catch (Exception)
            {
#if DEBUG
                throw;
#else
                messageBoxExShow ??= MessageBox.Show;
                messageBoxExShow(string.Format("Copying path {0} has failed, it will now be deleted for consistency", targetPath));
                RemoveFolderIfExists(targetPath, messageBoxExShow);
#endif
            }

        }

        /// <summary>
        /// Check if the files and directories are identical between <paramref name="fromPath"/> 
        /// and <paramref name="toPath"/>
        /// </summary>
        /// <param name="fromPath"></param>
        /// <param name="toPath"></param>
        /// <param name="messageBoxExShow"></param>
        /// <returns></returns>
        public static bool VerifyBothFolderFilesEqual(this string fromPath, string toPath, Func<string, MessageBoxResult> messageBoxExShow = null)
        {
            try
            {
                var fromDir = new DirectoryInfo(fromPath);
                var toDir = new DirectoryInfo(toPath);

                if (fromDir.GetFiles("*", SearchOption.AllDirectories).Length != toDir.GetFiles("*", SearchOption.AllDirectories).Length)
                    return false;

                if (fromDir.GetDirectories("*", SearchOption.AllDirectories).Length != toDir.GetDirectories("*", SearchOption.AllDirectories).Length)
                    return false;

                return true;
            }
            catch (Exception)
            {
#if DEBUG
                throw;
#else
                messageBoxExShow ??= MessageBox.Show;
                messageBoxExShow(string.Format("Unable to verify folders and files between {0} and {1}", fromPath, toPath));
                return false;
#endif
            }

        }

        /// <summary>
        /// Deletes a folder if it exists
        /// </summary>
        /// <param name="path"></param>
        /// <param name="messageBoxExShow"></param>
        public static void RemoveFolderIfExists(this string path, Func<string, MessageBoxResult> messageBoxExShow = null)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, true);
            }
            catch (Exception)
            {
#if DEBUG
                throw;
#else
                messageBoxExShow ??= MessageBox.Show;
                messageBoxExShow(string.Format("Not able to delete folder {0}, please go to the location and manually delete it", path));
#endif
            }
        }

        /// <summary>
        /// Attempts to delete a directory robustly with retry logic for locked files.
        /// This method tries to delete files individually with retries, then removes empty directories.
        /// Returns true if the directory was completely deleted, false if some files/folders remain.
        /// </summary>
        /// <param name="path">The directory path to delete</param>
        /// <param name="maxRetries">Maximum number of retry attempts for locked files (default: 3)</param>
        /// <param name="retryDelayMs">Delay in milliseconds between retries (default: 100ms)</param>
        /// <returns>True if directory was fully deleted, false if some items remain</returns>
        public static bool TryDeleteDirectoryRobust(string path, int maxRetries = 3, int retryDelayMs = 100)
        {
            if (!Directory.Exists(path))
                return true;

            bool fullyDeleted = true;

            try
            {
                // First, try to delete all files in the directory tree
                var files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);
                foreach (var file in files)
                {
                    bool fileDeleted = false;
                    for (int attempt = 0; attempt <= maxRetries; attempt++)
                    {
                        try
                        {
                            // Remove read-only attribute if present
                            var fileInfo = new FileInfo(file);
                            if (fileInfo.Exists && fileInfo.IsReadOnly)
                            {
                                fileInfo.IsReadOnly = false;
                            }

                            File.Delete(file);
                            fileDeleted = true;
                            break;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // File is in use or access denied, wait and retry
                            if (attempt < maxRetries)
                            {
                                System.Threading.Thread.Sleep(retryDelayMs);
                            }
                        }
                        catch (IOException)
                        {
                            // File is in use, wait and retry
                            if (attempt < maxRetries)
                            {
                                System.Threading.Thread.Sleep(retryDelayMs);
                            }
                        }
                        catch
                        {
                            // Other exceptions, don't retry
                            break;
                        }
                    }

                    if (!fileDeleted)
                    {
                        fullyDeleted = false;
                    }
                }

                // Then, try to delete all empty directories (from deepest to shallowest)
                var directories = Directory.GetDirectories(path, "*", SearchOption.AllDirectories)
                    .OrderByDescending(d => d.Length) // Delete deeper directories first
                    .ToArray();

                foreach (var directory in directories)
                {
                    try
                    {
                        if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                        {
                            Directory.Delete(directory, false);
                        }
                    }
                    catch
                    {
                        // If we can't delete an empty directory, mark as not fully deleted
                        fullyDeleted = false;
                    }
                }

                // Finally, try to delete the root directory itself
                try
                {
                    if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                    {
                        Directory.Delete(path, false);
                    }
                    else if (Directory.Exists(path))
                    {
                        fullyDeleted = false;
                    }
                }
                catch
                {
                    fullyDeleted = false;
                }
            }
            catch
            {
                fullyDeleted = false;
            }

            return fullyDeleted;
        }

        /// <summary>
        /// Checks if a directory exists
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        public static bool LocationExists(this string path)
        {
            return Directory.Exists(path);
        }

        /// <summary>
        /// Checks if a file exists
        /// </summary>
        /// <param name="filePath"></param>
        /// <returns></returns>
        public static bool FileExists(this string filePath)
        {
            return File.Exists(filePath);
        }

        /// <summary>
        /// Checks if a file or directory exists
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        public static bool FileOrLocationExists(this string path)
        {
            return LocationExists(path) || FileExists(path);
        }

        /// <summary>
        /// Moves the specified file or directory to the Recycle Bin.
        /// </summary>
        /// <param name="path">The path of the file or directory to move.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is null, empty, or whitespace.</exception>
        /// <exception cref="FileNotFoundException">Thrown when <paramref name="path"/> does not exist.</exception>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="path"/> cannot be moved to the Recycle Bin.</exception>
        /// <exception cref="OperationCanceledException">Thrown when the operation is canceled.</exception>
        public static void MoveToRecycleBin(this string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);

            var fullPath = NormalizePathForShellOperation(path);
            ValidateRecycleBinSupport(fullPath);

            try
            {
                File.GetAttributes(fullPath);
            }
            catch (FileNotFoundException)
            {
                throw new FileNotFoundException($"Path not found: {fullPath}", fullPath);
            }
            catch (DirectoryNotFoundException)
            {
                throw new FileNotFoundException($"Path not found: {fullPath}", fullPath);
            }

            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                MoveToRecycleBinCore(fullPath);
                return;
            }

            ExceptionDispatchInfo capturedException = null;
            var thread = new Thread(() =>
            {
                try
                {
                    MoveToRecycleBinCore(fullPath);
                }
                catch (Exception ex)
                {
                    capturedException = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            thread.Join();

            capturedException?.Throw();
        }

        private static string NormalizePathForShellOperation(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetPathRoot(fullPath);
            if (!string.IsNullOrEmpty(root) && fullPath.Length > root.Length)
            {
                fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            return fullPath;
        }

        private static void ValidateRecycleBinSupport(string fullPath)
        {
            if (fullPath.StartsWith(@"\\", StringComparison.Ordinal))
            {
                if (!fullPath.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase) ||
                    fullPath.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
                {
                    throw new NotSupportedException($"Network or UNC paths cannot be moved to the Recycle Bin: {fullPath}");
                }
            }

            var drivePath = fullPath.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase)
                ? fullPath[4..]
                : fullPath;

            var root = Path.GetPathRoot(drivePath);
            if (string.IsNullOrEmpty(root) || root.Length < 2 || root[1] != ':')
                throw new NotSupportedException($"Path does not support the Recycle Bin: {fullPath}");

            var driveInfo = new DriveInfo(root);
            switch (driveInfo.DriveType)
            {
                case DriveType.Network:
                case DriveType.CDRom:
                case DriveType.Ram:
                case DriveType.NoRootDirectory:
                case DriveType.Unknown:
                    throw new NotSupportedException($"Drive type '{driveInfo.DriveType}' does not support the Recycle Bin: {fullPath}");
            }
        }

        private static void MoveToRecycleBinCore(string fullPath)
        {
            PInvoke.SHCreateItemFromParsingName<IShellItem>(fullPath, null, out var shellItem).ThrowOnFailure();
            IFileOperation fileOperation = null;
            try
            {
                fileOperation = (IFileOperation)new FileOperation();
                fileOperation.SetOperationFlags(
                    FILEOPERATION_FLAGS.FOF_ALLOWUNDO |
                    FILEOPERATION_FLAGS.FOFX_RECYCLEONDELETE |
                    FILEOPERATION_FLAGS.FOFX_ADDUNDORECORD |
                    FILEOPERATION_FLAGS.FOF_SILENT |
                    FILEOPERATION_FLAGS.FOF_NOCONFIRMATION |
                    FILEOPERATION_FLAGS.FOF_NOERRORUI |
                    FILEOPERATION_FLAGS.FOFX_EARLYFAILURE);

                var sink = new RecycleBinProgressSink();
                fileOperation.DeleteItem(shellItem, sink);

                try
                {
                    fileOperation.PerformOperations();
                }
                catch (COMException ex)
                {
                    if (sink.CannotRecycle || IsRecycleBinFailureHResult(ex.HResult))
                        throw new NotSupportedException($"'{fullPath}' cannot be moved to the Recycle Bin.", ex);

                    if (ex.HResult is E_ABORT or COPYENGINE_E_USER_CANCELLED)
                        throw new OperationCanceledException("The Recycle Bin operation was canceled.", ex);

                    throw;
                }

                if (sink.CannotRecycle)
                    throw new NotSupportedException($"'{fullPath}' cannot be moved to the Recycle Bin.");

                if (sink.DeleteResult.Failed)
                    sink.DeleteResult.ThrowOnFailure();

                fileOperation.GetAnyOperationsAborted(out var aborted);
                if (aborted)
                    throw new OperationCanceledException("The Recycle Bin operation was canceled.");

                if (sink.PostDeleteCalled && !sink.Recycled)
                    throw new NotSupportedException($"'{fullPath}' was not moved to the Recycle Bin.");
            }
            finally
            {
                if (fileOperation is not null)
                    Marshal.FinalReleaseComObject(fileOperation);
                if (shellItem is not null)
                    Marshal.FinalReleaseComObject(shellItem);
            }
        }

        private const int E_ABORT = unchecked((int)0x80004004);
        private const int COPYENGINE_E_USER_CANCELLED = unchecked((int)0x80270000);
        private const int COPYENGINE_E_RECYCLE_BIN_NOT_FOUND = unchecked((int)0x80270033);
        private const int COPYENGINE_E_RECYCLE_SIZE_EXCEEDED = unchecked((int)0x80270035);
        private const int COPYENGINE_E_RECYCLE_FORCE_NUKE = unchecked((int)0x80270036);

        private static bool IsRecycleBinFailureHResult(int hResult) => hResult is
            COPYENGINE_E_RECYCLE_BIN_NOT_FOUND or
            COPYENGINE_E_RECYCLE_SIZE_EXCEEDED or
            COPYENGINE_E_RECYCLE_FORCE_NUKE;

        private sealed class RecycleBinProgressSink : IFileOperationProgressSink
        {
            public bool CannotRecycle { get; private set; }
            public bool PostDeleteCalled { get; private set; }
            public bool Recycled { get; private set; }
            public HRESULT DeleteResult { get; private set; }

            public void StartOperations() { }
            public void FinishOperations(HRESULT hrResult) { }
            public void PreRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName) { }
            public void PostRenameItem(uint dwFlags, IShellItem psiItem, PCWSTR pszNewName, HRESULT hrRename, IShellItem psiNewlyCreated) { }
            public void PreMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName) { }
            public void PostMoveItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrMove, IShellItem psiNewlyCreated) { }
            public void PreCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName) { }
            public void PostCopyItem(uint dwFlags, IShellItem psiItem, IShellItem psiDestinationFolder, PCWSTR pszNewName, HRESULT hrCopy, IShellItem psiNewlyCreated) { }

            public void PreDeleteItem(uint dwFlags, IShellItem psiItem)
            {
                if ((dwFlags & (uint)_TRANSFER_SOURCE_FLAGS.TSF_DELETE_RECYCLE_IF_POSSIBLE) == 0)
                {
                    CannotRecycle = true;
                    throw new COMException("Item cannot be moved to the Recycle Bin.", E_ABORT);
                }
            }

            public void PostDeleteItem(uint dwFlags, IShellItem psiItem, HRESULT hrDelete, IShellItem psiNewlyCreated)
            {
                PostDeleteCalled = true;
                DeleteResult = hrDelete;
                if (IsRecycleBinFailureHResult(hrDelete.Value))
                {
                    CannotRecycle = true;
                }
                else if (hrDelete.Succeeded && psiNewlyCreated is not null)
                {
                    Recycled = true;
                }
            }

            public void PreNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName) { }
            public void PostNewItem(uint dwFlags, IShellItem psiDestinationFolder, PCWSTR pszNewName, PCWSTR pszTemplateName, uint dwFileAttributes, HRESULT hrNew, IShellItem psiNewItem) { }
            public void UpdateProgress(uint iWorkTotal, uint iWorkSoFar) { }
            public void ResetTimer() { }
            public void PauseTimer() { }
            public void ResumeTimer() { }
        }

        /// <summary>
        /// Open a directory window (using the OS's default handler, usually explorer)
        /// </summary>
        /// <param name="fileOrFolderPath"></param>
        /// <param name="messageBoxExShow"></param>
        public static void OpenPath(string fileOrFolderPath, Func<string, MessageBoxResult> messageBoxExShow = null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = FileExplorerProgramName,
                UseShellExecute = true,
                Arguments = '"' + fileOrFolderPath + '"'
            };
            try
            {
                if (LocationExists(fileOrFolderPath) || FileExists(fileOrFolderPath))
                    Process.Start(psi);
            }
            catch (Exception)
            {
#if DEBUG
                throw;
#else
                messageBoxExShow ??= MessageBox.Show;
                messageBoxExShow(string.Format("Unable to open the path {0}, please check if it exists", fileOrFolderPath));
#endif
            }
        }

        /// <summary>
        /// Open a file with associated application
        /// </summary>
        /// <param name="filePath">File path</param>
        /// <param name="workingDir">Working directory</param>
        /// <param name="asAdmin">Open as Administrator</param>
        /// <param name="messageBoxExShow"></param>
        public static void OpenFile(string filePath, string workingDir = "", bool asAdmin = false, Func<string, MessageBoxResult> messageBoxExShow = null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = filePath,
                UseShellExecute = true,
                WorkingDirectory = workingDir,
                Verb = asAdmin ? "runas" : string.Empty
            };
            try
            {
                if (FileExists(filePath))
                    Process.Start(psi);
            }
            catch (Exception)
            {
#if DEBUG
                throw;
#else
                messageBoxExShow ??= MessageBox.Show;
                messageBoxExShow(string.Format("Unable to open the path {0}, please check if it exists", filePath));
#endif
            }
        }

        ///<summary>
        /// This checks whether a given string is a zip file path.
        /// By default does not check if the zip file actually exist on disk, can do so by
        /// setting checkFileExists = true.
        ///</summary>
        public static bool IsZipFilePath(string querySearchString, bool checkFileExists = false)
        {
            if (IsLocationPathString(querySearchString)
                && Path.GetExtension(querySearchString).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (checkFileExists)
                    return FileExists(querySearchString);

                return true;
            }

            return false;
        }

        ///<summary>
        /// This checks whether a given string is a directory path or network location string. 
        /// It does not check if location actually exists.
        ///</summary>
        public static bool IsLocationPathString(this string querySearchString)
        {
            if (string.IsNullOrEmpty(querySearchString) || querySearchString.Length < 3)
                return false;

            // // shared folder location, and not \\\location\
            if (querySearchString.StartsWith(@"\\")
                && querySearchString[2] != '\\')
                return true;

            // c:\
            if (char.IsLetter(querySearchString[0])
                && querySearchString[1] == ':'
                && querySearchString[2] == '\\')
            {
                return querySearchString.Length == 3 || querySearchString[3] != '\\';
            }

            return false;
        }

        ///<summary>
        /// Gets the previous level directory from a path string.
        /// Checks that previous level directory exists and returns it 
        /// as a path string, or empty string if doesn't exist
        ///</summary>
        public static string GetPreviousExistingDirectory(Func<string, bool> locationExists, string path)
        {
            var index = path.LastIndexOf('\\');
            if (index > 0 && index < (path.Length - 1))
            {
                string previousDirectoryPath = path[..(index + 1)];
                return locationExists(previousDirectoryPath) ? previousDirectoryPath : string.Empty;
            }
            else
            {
                return string.Empty;
            }
        }

        ///<summary>
        /// Returns the previous level directory if path incomplete (does not end with '\').
        /// Does not check if previous level directory exists.
        /// Returns passed in string if is complete path
        ///</summary>
        public static string ReturnPreviousDirectoryIfIncompleteString(string path)
        {
            if (!path.EndsWith("\\"))
            {
                // not full path, get previous level directory string
                var indexOfSeparator = path.LastIndexOf('\\');

                return path[..(indexOfSeparator + 1)];
            }

            return path;
        }

        /// <summary>
        /// Returns if <paramref name="parentPath"/> contains <paramref name="subPath"/>. Equal paths are not considered to be contained by default.
        /// From https://stackoverflow.com/a/66877016
        /// </summary>
        /// <param name="parentPath">Parent path</param>
        /// <param name="subPath">Sub path</param>
        /// <param name="allowEqual">If <see langword="true"/>, when <paramref name="parentPath"/> and <paramref name="subPath"/> are equal, returns <see langword="true"/></param>
        /// <returns></returns>
        public static bool PathContains(string parentPath, string subPath, bool allowEqual = false)
        {
            // Missing Windows special folders return an empty path, not the drive root.
            if (string.IsNullOrEmpty(parentPath)) return false;

            var rel = Path.GetRelativePath(parentPath.EnsureTrailingSlash(), subPath);
            return (rel != "." || allowEqual)
                   && rel != ".."
                   && !rel.StartsWith("../")
                   && !rel.StartsWith(@"..\")
                   && !Path.IsPathRooted(rel);
        }
        
        /// <summary>
        /// Returns path ended with "\"
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        public static string EnsureTrailingSlash(this string path)
        {
            return path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }

        /// <summary>
        /// Validates a directory, creating it if it doesn't exist
        /// </summary>
        /// <param name="path"></param>
        public static void ValidateDirectory(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        /// <summary>
        /// Validates a data directory, synchronizing it by ensuring all files from a bundled source directory exist in it.
        /// If files are missing or outdated, they are copied from the bundled directory to the data directory.
        /// </summary>
        /// <param name="bundledDataDirectory"></param>
        /// <param name="dataDirectory"></param>
        public static void ValidateDataDirectory(string bundledDataDirectory, string dataDirectory)
        {
            if (!Directory.Exists(dataDirectory))
            {
                Directory.CreateDirectory(dataDirectory);
            }

            foreach (var bundledDataPath in Directory.GetFiles(bundledDataDirectory))
            {
                var data = Path.GetFileName(bundledDataPath);
                if (data == null) continue;
                var dataPath = Path.Combine(dataDirectory, data);
                if (!File.Exists(dataPath))
                {
                    File.Copy(bundledDataPath, dataPath);
                }
                else
                {
                    var time1 = new FileInfo(bundledDataPath).LastWriteTimeUtc;
                    var time2 = new FileInfo(dataPath).LastWriteTimeUtc;
                    if (time1 != time2)
                    {
                        File.Copy(bundledDataPath, dataPath, true);
                    }
                }
            }
        }

        /// <summary>
        /// Resolves a path that may be relative to an absolute path.
        /// If the path is already absolute, returns it as-is.
        /// If the path is not rooted (as determined by <see cref="Path.IsPathRooted(string)"/>), resolves it relative to ProgramDirectory.
        /// </summary>
        /// <param name="path">The path to resolve</param>
        /// <returns>An absolute path</returns>
        public static string ResolveAbsolutePath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return path;

            // If already absolute, return as-is
            if (Path.IsPathFullyQualified(path))
                return path;

            // Resolve relative to ProgramDirectory, handling invalid path formats gracefully
            try
            {
                return Path.GetFullPath(Path.Combine(Directory.GetParent(Assembly.GetExecutingAssembly().Location).ToString(), path));
            }
            catch (Exception)
            {
                // If the path cannot be resolved (invalid characters, format, or too long),
                // return the original path to avoid crashing the application.
                return path;
            }
        }
    }
}
