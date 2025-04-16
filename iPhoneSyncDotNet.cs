using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Threading;
using Newtonsoft.Json;
using MediaDevices;

class Program
{
    class AppConfig
    {
        public PathsConfig Paths { get; set; }
        public EmailConfig Email { get; set; }
    }

    class PathsConfig
    {
        public string BaseDownloadPath { get; set; }
        public string DCIMPath { get; set; }
    }

    class EmailConfig
    {
        public string SmtpHost { get; set; }
        public int SmtpPort { get; set; }
        public string SenderEmail { get; set; }
        public string SenderPassword { get; set; }
        public string RecipientEmail { get; set; }
    }

    static AppConfig LoadConfig(string path)
    {
        return JsonConvert.DeserializeObject<AppConfig>(File.ReadAllText(path));
    }

    static void Main(string[] args)
    {
        var config = LoadConfig("appsettings.json");
        string baseDownloadPath = config.Paths.BaseDownloadPath;
        string dcimPath = config.Paths.DCIMPath;
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        string logPath = Path.Combine(baseDownloadPath, $"sync_log_{timestamp}.txt");
        string csvPath = Path.Combine(baseDownloadPath, $"sync_summary_{timestamp}.csv");

        Directory.CreateDirectory(baseDownloadPath);

        int copiedCount = 0, skippedCount = 0, failedCount = 0, deletedCount = 0, errorMovedCount = 0;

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

                if (!device.DirectoryExists(dcimPath))
                {
                    Log("DCIM folder not found on device.", ConsoleColor.Red);
                    return;
                }

                try
                {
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
                            MediaFileInfo info;
                            try { 
                             info = device.GetFileInfo(file);
                            }catch(Exception ex)
                            {
                                Log("Error getting file info: " + ex.Message, ConsoleColor.Red);
                                failedCount++;
                                continue;
                            }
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
                                bool shouldCopy = !File.Exists(targetFile) || new FileInfo(targetFile).Length != (long)info.Length;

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
                }
                catch (Exception dirEx)
                {
                    Log("Error : " + dirEx.Message, ConsoleColor.Red);
                }
                //device.Disconnect();

                // Summary log
                Log("========== SUMMARY ==========", ConsoleColor.White);
                Log($"📸 Files Copied     : {copiedCount}", ConsoleColor.Green);
                Log($"⏩ Files Skipped    : {skippedCount}", ConsoleColor.Gray);
                Log($"❌ Copy Failures    : {failedCount}", ConsoleColor.Red);
                Log($"🗑️ Files Deleted    : {deletedCount}", ConsoleColor.DarkGray);
                Log($"🚫 Moved to Error   : {errorMovedCount}", ConsoleColor.Magenta);
                Log("=============================\n", ConsoleColor.White);

                File.WriteAllText(csvPath, $"Timestamp,Copied,Skipped,Failed,Deleted,MovedToError\n{timestamp},{copiedCount},{skippedCount},{failedCount},{deletedCount},{errorMovedCount}");

            }
            catch (Exception ex)
            {
                Log("Unexpected error: " + ex.Message, ConsoleColor.Red);
            }
        }

        SendSummaryEmail(config.Email, $"iPhone Sync Report - {timestamp}",
                    $"iPhone Backup Sync Summary:\n\n" +
                    $"Copied    : {copiedCount}\n" +
                    $"Skipped   : {skippedCount}\n" +
                    $"Failed    : {failedCount}\n" +
                    $"Deleted   : {deletedCount}\n" +
                    $"To _Error : {errorMovedCount}\n\n" +
                    $"Log File  : {logPath}\n" +
                    $"CSV File  : {csvPath}",
                    logPath, csvPath);
    }

    static void SendSummaryEmail(EmailConfig emailConfig, string subject, string body, string logPath, string csvPath)
    {
        try
        {
            var smtp = new SmtpClient(emailConfig.SmtpHost, emailConfig.SmtpPort)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(emailConfig.SenderEmail, emailConfig.SenderPassword)
            };

            var mail = new MailMessage(emailConfig.SenderEmail, emailConfig.RecipientEmail, subject, body);

            if (File.Exists(logPath))
                mail.Attachments.Add(new Attachment(logPath));

            if (File.Exists(csvPath))
                mail.Attachments.Add(new Attachment(csvPath));

            smtp.Send(mail);

            Console.ForegroundColor = ConsoleColor.Blue;
            Console.WriteLine("\u2705 Summary email with attachments sent.");
            Console.ResetColor();
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("\u274c Failed to send summary email: " + ex.Message);
            Console.ResetColor();
        }
    }
}
