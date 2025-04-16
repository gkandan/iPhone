using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Threading;
using MediaDevices;

class Program
{
    static void Main(string[] args)
    {
        string baseDownloadPath = "E:\\Primary\\Photos\\TempiPhone\\iPhoneBackup";
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string logPath = Path.Combine(baseDownloadPath, $"sync_log_{timestamp}.txt");

        Directory.CreateDirectory(baseDownloadPath);

        // Summary counters
        int copiedCount = 0;
        int skippedCount = 0;
        int failedCount = 0;
        int deletedCount = 0;
        int errorMovedCount = 0;

        using (StreamWriter log = new StreamWriter(logPath, append: true) { AutoFlush = true })
        {
            void Log(string message, ConsoleColor color = ConsoleColor.White)
            {
                Console.ForegroundColor = color;
                Console.WriteLine(message);
                Console.ResetColor();
                log.WriteLine(message);
            }

            try
            {
                var devices = MediaDevice.GetDevices();
                if (!devices.Any())
                {
                    Log("No MTP devices found. Exiting.", ConsoleColor.Red);
                    return;
                }

                var device = devices.FirstOrDefault(d => d.FriendlyName.Contains("iPhone"));
                if (device == null)
                {
                    Log("No Apple iPhone found among connected MTP devices.", ConsoleColor.Red);
                    return;
                }

                device.Connect();

                string dcimPath = "Internal Storage";
                if (!device.DirectoryExists(dcimPath))
                {
                    Log("DCIM folder not found on device.", ConsoleColor.Red);
                    return;
                }

                var folders = device.GetDirectories(dcimPath);
                foreach (var folder in folders)
                {
                    if (!device.DirectoryExists(folder))
                    {
                        Log($"Skipping missing directory: {folder}", ConsoleColor.Yellow);
                        continue;
                    }

                    var files = device.GetFiles(folder);
                    foreach (var file in files)
                    {
                        var info = device.GetFileInfo(file);
                        DateTime fileDate = info.CreationTime ?? DateTime.Now;
                        string monthFolder = fileDate.Month + "_" + CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(fileDate.Month);
                        string yearFolder = fileDate.Year.ToString();

                        string targetDir = Path.Combine(baseDownloadPath, yearFolder, monthFolder);
                        string errorTargetDir = Path.Combine(targetDir, "_Error");
                        Directory.CreateDirectory(targetDir);

                        string fileName = Path.GetFileName(file);
                        string targetFile = Path.Combine(targetDir, fileName);
                        string errTargetFile = Path.Combine(errorTargetDir, fileName);

                        try
                        {
                            bool shouldCopy = !File.Exists(targetFile) || new FileInfo(targetFile).Length != info.Length;

                            if (shouldCopy)
                            {
                                Log($"Copying: {file} -> {targetFile}", ConsoleColor.Cyan);

                                bool success = false;
                                for (int attempt = 0; attempt < 3 && !success; attempt++)
                                {
                                    try
                                    {
                                        device.DownloadFile(file, targetFile);
                                        success = true;
                                    }
                                    catch
                                    {
                                        Thread.Sleep(500);
                                    }
                                }

                                if (!success)
                                    throw new Exception("Download failed after retries.");

                                if (info.CreationTime.HasValue || info.LastWriteTime.HasValue)
                                {
                                    DateTime minTime = info.CreationTime.HasValue && info.LastWriteTime.HasValue
                                        ? (info.CreationTime.Value < info.LastWriteTime.Value ? info.CreationTime.Value : info.LastWriteTime.Value)
                                        : info.CreationTime ?? info.LastWriteTime ?? DateTime.Now;

                                    File.SetCreationTime(targetFile, minTime);
                                    File.SetLastWriteTime(targetFile, minTime);
                                }

                                Log("Copied successfully.", ConsoleColor.Green);
                                copiedCount++;

                                try
                                {
                                    device.DeleteFile(file);
                                    Log("Deleted from device.", ConsoleColor.DarkGray);
                                    deletedCount++;
                                }
                                catch (Exception delEx)
                                {
                                    Log("Failed to delete from device: " + delEx.Message, ConsoleColor.Yellow);
                                }
                            }
                            else
                            {
                                Log("Skipped existing file: " + targetFile, ConsoleColor.DarkGray);
                                skippedCount++;
                            }
                        }
                        catch (Exception fileEx)
                        {
                            Log("Error processing file: " + file + " Error: " + fileEx.Message, ConsoleColor.Red);
                            failedCount++;

                            try
                            {
                                if (File.Exists(targetFile))
                                {
                                    Directory.CreateDirectory(errorTargetDir);
                                    File.Move(targetFile, errTargetFile);
                                    Log("Moved partially copied file to error folder: " + errTargetFile, ConsoleColor.Magenta);
                                    errorMovedCount++;
                                }
                            }
                            catch (Exception moveEx)
                            {
                                Log("Failed to move file to error folder: " + moveEx.Message, ConsoleColor.Red);
                            }
                        }
                    }
                }

                device.Disconnect();
                Log("Sync completed successfully.\n", ConsoleColor.Green);

                // Summary Report
                Log("========== SUMMARY ==========", ConsoleColor.White);
                Log($"📸 Files Copied     : {copiedCount}", ConsoleColor.Green);
                Log($"⏩ Files Skipped    : {skippedCount}", ConsoleColor.Gray);
                Log($"❌ Copy Failures    : {failedCount}", ConsoleColor.Red);
                Log($"🗑️ Files Deleted    : {deletedCount}", ConsoleColor.DarkGray);
                Log($"🚫 Moved to Error   : {errorMovedCount}", ConsoleColor.Magenta);
                Log("=============================\n", ConsoleColor.White);
            }
            catch (Exception ex)
            {
                Log("Unexpected error: " + ex.Message, ConsoleColor.Red);
            }
        }
    }
}
