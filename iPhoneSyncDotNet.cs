using System;
using System.IO;
using System.Linq;
using System.Globalization;
using MediaDevices;

class Program
{
    static void Main(string[] args)
    {
        string baseDownloadPath = "E:\\Primary\\Photos\\TempiPhone\\iPhoneBackup";
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string logPath = Path.Combine(baseDownloadPath, $"sync_log_{timestamp}.txt");

        Directory.CreateDirectory(baseDownloadPath);

        using (StreamWriter log = new StreamWriter(logPath, append: true) { AutoFlush = true })
        {
            void Log(string message)
            {
                Console.WriteLine(message);
                log.WriteLine(message);
            }

            try
            {
                var devices = MediaDevice.GetDevices();
                if (!devices.Any())
                {
                    Log("No MTP devices found. Exiting.");
                    return;
                }

                var device = devices.FirstOrDefault(d => d.FriendlyName.Contains("iPhone"));
                if (device == null)
                {
                    Log("No Apple iPhone found among connected MTP devices.");
                    return;
                }

                device.Connect();

                string dcimPath = "Internal Storage";
                if (!device.DirectoryExists(dcimPath))
                {
                    Log("DCIM folder not found on device.");
                    return;
                }

                var folders = device.GetDirectories(dcimPath);
                foreach (var folder in folders)
                {
                    if (!device.DirectoryExists(folder))
                    {
                        Log($"Skipping missing directory: {folder}");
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
                        string errorTargetDir = Path.Combine(baseDownloadPath, yearFolder, monthFolder, "_Error");
                        Directory.CreateDirectory(targetDir);

                        string fileName = Path.GetFileName(file);
                        string targetFile = Path.Combine(targetDir, fileName);
                        string errTargetFile = Path.Combine(errorTargetDir, fileName);

                        try
                        {

                            bool shouldCopy = !File.Exists(targetFile) || new FileInfo(targetFile).Length == 0;

                            if (shouldCopy)
                            {
                                Log($"Copying: {file} -> {targetFile}");
                                device.DownloadFile(file, targetFile);
                                if (info.CreationTime.HasValue || info.LastWriteTime.HasValue)
                                {
                                    DateTime minTime = info.CreationTime.HasValue && info.LastWriteTime.HasValue
                                        ? (info.CreationTime.Value < info.LastWriteTime.Value ? info.CreationTime.Value : info.LastWriteTime.Value)
                                        : info.CreationTime ?? info.LastWriteTime ?? DateTime.Now;

                                    File.SetCreationTime(targetFile, minTime);
                                    File.SetLastWriteTime(targetFile, minTime);
                                }
                                Log("Copied successfully.");

                                try
                                {
                                    device.DeleteFile(file);
                                    Log("Deleted from device.");
                                }
                                catch (Exception delEx)
                                {
                                    Log("Failed to delete from device: " + delEx.Message);
                                }
                            }
                            else
                            {
                                Log("Skipped existing file: " + targetFile);
                            }
                        }
                        catch (Exception fileEx)
                        {
                            Log("Error processing file: " + file + " Error: " + fileEx.Message);
                            try
                            {
                                if (File.Exists(targetFile))
                                {
                                    Directory.CreateDirectory(errorTargetDir);
                                    File.Move(targetFile, errTargetFile);
                                    Log("Moved partially copied file to error folder: " + errTargetFile);
                                }
                            }
                            catch (Exception moveEx)
                            {
                                Log("Failed to move file to error folder: " + moveEx.Message);
                            }
                        }
                    }
                }

                device.Disconnect();
                Log("Sync completed successfully.");
            }
            catch (Exception ex)
            {
                Log("Unexpected error: " + ex.Message);
            }
        }
    }
}
