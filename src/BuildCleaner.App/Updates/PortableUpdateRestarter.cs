using System.Diagnostics;
using System.IO;
using System.Text;

namespace BuildCleaner.App.Updates;

public static class PortableUpdateRestarter
{
    public static void LaunchReplaceAndRestart(
        string currentExePath,
        string stagedUpdateExePath,
        string workingDataDir)
    {
        if (!File.Exists(stagedUpdateExePath))
        {
            throw new FileNotFoundException("Staged update file not found.", stagedUpdateExePath);
        }

        string helperScriptPath = Path.Combine(workingDataDir, "apply-update.cmd");
        int currentPid = Environment.ProcessId;

        string safeCurrent = currentExePath.Replace("\"", "\"\"");
        string safeStaged = stagedUpdateExePath.Replace("\"", "\"\"");

        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal EnableExtensions");
        sb.AppendLine($"set \"TARGET_PID={currentPid}\"");
        sb.AppendLine($"set \"TARGET_EXE={safeCurrent}\"");
        sb.AppendLine($"set \"NEW_EXE={safeStaged}\"");
        sb.AppendLine($"set \"BACKUP_EXE={safeCurrent}.old\"");
        sb.AppendLine();
        sb.AppendLine(":wait_exit");
        sb.AppendLine("tasklist /FI \"PID eq %TARGET_PID%\" /NH 2>nul | findstr /R /C:\"^[^ ]*  *%TARGET_PID% \" >nul");
        sb.AppendLine("if not errorlevel 1 (");
        sb.AppendLine("    ping -n 2 127.0.0.1 >nul");
        sb.AppendLine("    goto wait_exit");
        sb.AppendLine(")");
        sb.AppendLine();
        sb.AppendLine("if exist \"%BACKUP_EXE%\" del /F /Q \"%BACKUP_EXE%\" >nul 2>&1");
        sb.AppendLine("if exist \"%TARGET_EXE%\" move /Y \"%TARGET_EXE%\" \"%BACKUP_EXE%\" >nul 2>&1");
        sb.AppendLine("move /Y \"%NEW_EXE%\" \"%TARGET_EXE%\" >nul 2>&1");
        sb.AppendLine("if errorlevel 1 (");
        sb.AppendLine("    if exist \"%BACKUP_EXE%\" move /Y \"%BACKUP_EXE%\" \"%TARGET_EXE%\" >nul 2>&1");
        sb.AppendLine("    goto cleanup");
        sb.AppendLine(")");
        sb.AppendLine("if exist \"%BACKUP_EXE%\" del /F /Q \"%BACKUP_EXE%\" >nul 2>&1");
        sb.AppendLine("start \"\" \"%TARGET_EXE%\"");
        sb.AppendLine();
        sb.AppendLine(":cleanup");
        sb.AppendLine("del /F /Q \"%~f0\" >nul 2>&1");

        File.WriteAllText(helperScriptPath, sb.ToString(), Encoding.ASCII);

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C \"\"{helperScriptPath}\"\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };

        Process.Start(psi);
    }
}
