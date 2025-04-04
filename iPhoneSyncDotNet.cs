using System;
using System.IO;
using System.Linq;
using System.Globalization;
using MediaDevices;

class Program
{
    static void Main(string[] args)
    {
        string baseDownloadPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "iPhoneBackup");
        string logPath = Path.Combine(baseDownloadPath, "sync_log.txt");
        Directory.CreateDirectory(baseDownloadPath);

        using (StreamWriter log = File.AppendText(logPath))
        {
            try
            {
                var devices = MediaDevice.GetDevices();
                if (!devices.Any())
                {
                    log.WriteLine("No MTP devices found. Exiting.");
                    return;
                }

                var device = devices.First();
                device.Connect();

                string dcimPath = "Internal Storage";
                var folders = device.GetDirectories(dcimPath);

                foreach (var folder in folders)
                {
                    var files = device.GetFiles(folder);
                    foreach (var file in files)
                    {
                        try
                        {
                            var info = device.GetFileInfo(file);
                            DateTime fileDate = info.CreationTime ?? DateTime.Now;
                            string monthFolder = fileDate.Month + "_" + CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(fileDate.Month);
                            string yearFolder = fileDate.Year.ToString();

                            string targetDir = Path.Combine(baseDownloadPath, yearFolder, monthFolder);
                            Directory.CreateDirectory(targetDir);

                            string fileName = Path.GetFileName(file);
                            string targetFile = Path.Combine(targetDir, fileName);

                            if (!File.Exists(targetFile))
                            {
                                log.WriteLine($"Copying: {file} -> {targetFile}");
                                device.DownloadFile(file, targetFile);
                                log.WriteLine("Copied successfully.");

                                try
                                {
                                    device.DeleteFile(file);
                                    log.WriteLine("Deleted from device.");
                                }
                                catch (Exception delEx)
                                {
                                    log.WriteLine("Failed to delete from device: " + delEx.Message);
                                }
                            }
                            else
                            {
                                log.WriteLine("Skipped existing file: " + targetFile);
                            }
                        }
                        catch (Exception fileEx)
                        {
                            log.WriteLine("Error processing file: " + file + " Error: " + fileEx.Message);
                        }
                    }
                }

                device.Disconnect();
            }
            catch (Exception ex)
            {
                log.WriteLine("Unexpected error: " + ex.Message);
            }
        }
    }
}
