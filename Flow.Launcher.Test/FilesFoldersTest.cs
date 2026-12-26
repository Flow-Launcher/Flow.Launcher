using Flow.Launcher.Plugin.SharedCommands;
using NUnit.Framework;
using NUnit.Framework.Legacy;
using System;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace Flow.Launcher.Test
{
    [TestFixture]
    
    public class FilesFoldersTest
    {
        // Testcases from https://stackoverflow.com/a/31941905/20703207
        // Disk
        [TestCase(@"c:", @"c:\foo", true)]
        [TestCase(@"c:\", @"c:\foo", true)]
        // Slash
        [TestCase(@"c:\foo\bar\", @"c:\foo\", false)]
        [TestCase(@"c:\foo\bar", @"c:\foo\", false)]
        [TestCase(@"c:\foo", @"c:\foo\bar", true)]
        [TestCase(@"c:\foo\", @"c:\foo\bar", true)]
        // File
        [TestCase(@"c:\foo", @"c:\foo\a.txt", true)]
        [TestCase(@"c:\foo", @"c:/foo/a.txt", true)]
        [TestCase(@"c:\FOO\a.txt", @"c:\foo", false)]
        [TestCase(@"c:\foo\a.txt", @"c:\foo\", false)]
        [TestCase(@"c:\foobar\a.txt", @"c:\foo", false)]
        [TestCase(@"c:\foobar\a.txt", @"c:\foo\", false)]
        [TestCase(@"c:\foo\", @"c:\foo.txt", false)]
        // Prefix
        [TestCase(@"c:\foo", @"c:\foobar", false)]
        [TestCase(@"C:\Program", @"C:\Program Files\", false)]
        [TestCase(@"c:\foobar", @"c:\foo\a.txt", false)]
        [TestCase(@"c:\foobar\", @"c:\foo\a.txt", false)]
        // Edge case
        [TestCase(@"c:\foo", @"c:\foo\..\bar\baz", false)]
        [TestCase(@"c:\bar", @"c:\foo\..\bar\baz", true)]
        [TestCase(@"c:\barr", @"c:\foo\..\bar\baz", false)]
        public void GivenTwoPaths_WhenCheckPathContains_ThenShouldBeExpectedResult(string parentPath, string path, bool expectedResult)
        {
            ClassicAssert.AreEqual(expectedResult, FilesFolders.PathContains(parentPath, path));
        }

        // Equality
        [TestCase(@"c:\foo", @"c:\foo", false)]
        [TestCase(@"c:\foo\", @"c:\foo", false)]
        [TestCase(@"c:\foo", @"c:\foo\", false)]
        [TestCase(@"c:\foo", @"c:\foo", true)]
        [TestCase(@"c:\foo\", @"c:\foo", true)]
        [TestCase(@"c:\foo", @"c:\foo\", true)]
        public void GivenTwoPathsAreTheSame_WhenCheckPathContains_ThenShouldBeExpectedResult(string parentPath, string path, bool expectedResult)
        {
            ClassicAssert.AreEqual(expectedResult, FilesFolders.PathContains(parentPath, path, allowEqual: expectedResult));
        }

        [TestCase(null, false)]
        [TestCase("", false)]
        [TestCase(null, true)]
        [TestCase("", true)]
        public void GivenMissingParent_WhenCheckPathContains_ThenShouldNotContainPath(string parentPath, bool allowEqual)
        {
            var path = Path.GetFullPath("foo");
            ClassicAssert.IsFalse(FilesFolders.PathContains(parentPath, path, allowEqual));
        }

        [TestCase(@"c:\foo\plugin.zip", true)]
        [TestCase(@"c:\foo\plugin.ZIP", true)]
        [TestCase(@"c:\foo\plugin.Zip", true)]
        [TestCase(@"\\server\share\plugin.zip", true)]
        [TestCase(@"c:\foo\plugin.zip.txt", false)]
        [TestCase(@"c:\foo\zip", false)]
        [TestCase(@"plugin.zip", false)]
        public void GivenPath_WhenCheckIsZipFilePath_ThenShouldBeExpectedResult(string path, bool expectedResult)
        {
            ClassicAssert.AreEqual(expectedResult, FilesFolders.IsZipFilePath(path));
        }

        [Test]
        public void TryDeleteDirectoryRobust_WhenDirectoryDoesNotExist_ReturnsTrue()
        {
            // Arrange
            string nonExistentPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

            // Act
            bool result = FilesFolders.TryDeleteDirectoryRobust(nonExistentPath);

            // Assert
            ClassicAssert.IsTrue(result);
        }

        [Test]
        public void TryDeleteDirectoryRobust_WhenDirectoryIsEmpty_DeletesSuccessfully()
        {
            // Arrange
            string tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);

            // Act
            bool result = FilesFolders.TryDeleteDirectoryRobust(tempDir);

            // Assert
            ClassicAssert.IsTrue(result);
            ClassicAssert.IsFalse(Directory.Exists(tempDir));
        }

        [Test]
        public void TryDeleteDirectoryRobust_WhenDirectoryHasFiles_DeletesSuccessfully()
        {
            // Arrange
            string tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(Path.Combine(tempDir, "test.txt"), "test content");

            // Act
            bool result = FilesFolders.TryDeleteDirectoryRobust(tempDir);

            // Assert
            ClassicAssert.IsTrue(result);
            ClassicAssert.IsFalse(Directory.Exists(tempDir));
        }

        [Test]
        public void TryDeleteDirectoryRobust_WhenDirectoryHasNestedStructure_DeletesSuccessfully()
        {
            // Arrange
            string tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);
            string subDir1 = Path.Combine(tempDir, "SubDir1");
            string subDir2 = Path.Combine(tempDir, "SubDir2");
            Directory.CreateDirectory(subDir1);
            Directory.CreateDirectory(subDir2);
            File.WriteAllText(Path.Combine(subDir1, "file1.txt"), "content1");
            File.WriteAllText(Path.Combine(subDir2, "file2.txt"), "content2");
            File.WriteAllText(Path.Combine(tempDir, "root.txt"), "root content");

            // Act
            bool result = FilesFolders.TryDeleteDirectoryRobust(tempDir);

            // Assert
            ClassicAssert.IsTrue(result);
            ClassicAssert.IsFalse(Directory.Exists(tempDir));
        }

        [Test]
        public void TryDeleteDirectoryRobust_WhenFileIsReadOnly_RemovesAttributeAndDeletes()
        {
            // Arrange
            string tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(tempDir);
            string filePath = Path.Combine(tempDir, "readonly.txt");
            File.WriteAllText(filePath, "readonly content");
            File.SetAttributes(filePath, FileAttributes.ReadOnly);

            // Act
            bool result = FilesFolders.TryDeleteDirectoryRobust(tempDir);

            // Assert
            ClassicAssert.IsTrue(result);
            ClassicAssert.IsFalse(Directory.Exists(tempDir));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void MoveToRecycleBin_WhenPathIsNullOrWhitespace_ThrowsArgumentException(string invalidPath)
        {
            Assert.Catch<ArgumentException>(() => invalidPath.MoveToRecycleBin());
        }

        [Test]
        public void MoveToRecycleBin_WhenPathDoesNotExist_ThrowsFileNotFoundException()
        {
            string nonExistentPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

            Assert.Throws<FileNotFoundException>(() => nonExistentPath.MoveToRecycleBin());
        }

        [Test]
        public void MoveToRecycleBin_WhenPathIsUnc_ThrowsNotSupportedException()
        {
            string uncPath = @"\\localhost\nonexistent_share\test.txt";

            Assert.Throws<NotSupportedException>(() => uncPath.MoveToRecycleBin());
        }

        [Test]
        public void MoveToRecycleBin_WhenFileExists_MovesToRecycleBin()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"fl_test_{Path.GetRandomFileName()}.txt");
            File.WriteAllText(tempFile, "recycle bin test");
            bool cleanedUp = false;

            try
            {
                tempFile.MoveToRecycleBin();

                ClassicAssert.IsFalse(File.Exists(tempFile));
                cleanedUp = TryCleanupRecycledTestItem(tempFile);
                ClassicAssert.IsTrue(cleanedUp, "Expected file to exist in Recycle Bin.");
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
                if (!cleanedUp)
                    TryCleanupRecycledTestItem(tempFile);
            }
        }

        [Test]
        public void MoveToRecycleBin_WhenDirectoryExists_MovesToRecycleBin()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"fl_test_{Path.GetRandomFileName()}");
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(Path.Combine(tempDir, "nested.txt"), "recycle bin dir test");
            bool cleanedUp = false;

            try
            {
                tempDir.MoveToRecycleBin();

                ClassicAssert.IsFalse(Directory.Exists(tempDir));
                cleanedUp = TryCleanupRecycledTestItem(tempDir);
                ClassicAssert.IsTrue(cleanedUp, "Expected directory to exist in Recycle Bin.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, true);
                if (!cleanedUp)
                    TryCleanupRecycledTestItem(tempDir);
            }
        }

        [Test]
        public async Task MoveToRecycleBin_WhenCalledFromMtaThread_MovesToRecycleBinAsync()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"fl_mta_{Path.GetRandomFileName()}.txt");
            File.WriteAllText(tempFile, "mta thread test");
            bool cleanedUp = false;

            try
            {
                await Task.Run(() => tempFile.MoveToRecycleBin());

                ClassicAssert.IsFalse(File.Exists(tempFile));
                cleanedUp = TryCleanupRecycledTestItem(tempFile);
                ClassicAssert.IsTrue(cleanedUp, "Expected file to exist in Recycle Bin.");
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
                if (!cleanedUp)
                    TryCleanupRecycledTestItem(tempFile);
            }
        }

        internal static bool TryCleanupRecycledTestItem(string originalFullPath)
        {
            var normalizedOriginal = Path.GetFullPath(originalFullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var root = Path.GetPathRoot(normalizedOriginal);
            if (string.IsNullOrEmpty(root))
                return false;

            var sid = WindowsIdentity.GetCurrent().User?.Value;
            if (string.IsNullOrEmpty(sid))
                return false;

            var recycleBinDir = Path.Combine(root, "$Recycle.Bin", sid);
            if (!Directory.Exists(recycleBinDir))
                return false;

            foreach (var infoFile in Directory.GetFiles(recycleBinDir, "$I*"))
            {
                var bytes = File.ReadAllBytes(infoFile);
                string recycledOriginalPath = ParseRecycleBinInfoPath(bytes);
                if (!string.Equals(recycledOriginalPath, normalizedOriginal, StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileName = Path.GetFileName(infoFile);
                var dataPath = Path.Combine(recycleBinDir, "$R" + fileName[2..]);

                bool dataExists = File.Exists(dataPath) || Directory.Exists(dataPath);
                if (!dataExists)
                    return false;

                if (File.Exists(dataPath))
                    File.Delete(dataPath);
                else if (Directory.Exists(dataPath))
                    Directory.Delete(dataPath, true);

                File.Delete(infoFile);
                return true;
            }

            return false;
        }

        private static string ParseRecycleBinInfoPath(byte[] bytes)
        {
            if (bytes.Length < 26)
                return string.Empty;

            long version = BitConverter.ToInt64(bytes, 0);
            int pathOffset = version >= 2 ? 28 : 24;
            if (bytes.Length <= pathOffset)
                return string.Empty;

            var path = Encoding.Unicode.GetString(bytes, pathOffset, bytes.Length - pathOffset);
            int nullIndex = path.IndexOf('\0');
            if (nullIndex >= 0)
                path = path[..nullIndex];

            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }
}
