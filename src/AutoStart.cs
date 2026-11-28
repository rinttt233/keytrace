using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Keytrace
{
    internal static class AutoStart
    {
        public const string AdminTaskName = "KeytraceNativeAdmin";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "KeytraceNative";

        public static bool RunEntryExists()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    object v = k == null ? null : k.GetValue(RunValue);
                    return v != null && v.ToString().Length > 0;
                }
            }
            catch { return false; }
        }

        public static bool SetRun(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\" --background");
                    else k.DeleteValue(RunValue, false);
                }
                return true;
            }
            catch { return false; }
        }

        public static bool AdminTaskExists()
        {
            string err;
            return Schtasks("/Query /TN \"" + AdminTaskName + "\"", out err);
        }

        /// <summary>需要管理员权限。成功后同时移除普通自启，避免登录时启动两份。</summary>
        public static bool InstallAdminTask(out string error)
        {
            error = null;
            string path = Path.Combine(Path.GetTempPath(), "keytrace-autostart.xml");
            try
            {
                File.WriteAllText(path, BuildXml(), Encoding.Unicode);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            bool ok = Schtasks("/Create /F /TN \"" + AdminTaskName + "\" /XML \"" + path + "\"", out error);
            try { File.Delete(path); } catch { }
            if (!ok)
            {
                if (string.IsNullOrEmpty(error)) error = "创建计划任务失败（可能被安全软件阻止）";
                return false;
            }
            SetRun(false);
            return true;
        }

        public static bool RemoveAdminTask(out string error)
        {
            bool ok = Schtasks("/Delete /F /TN \"" + AdminTaskName + "\"", out error);
            if (!ok && string.IsNullOrEmpty(error)) error = "删除计划任务失败";
            return ok;
        }

        private static string BuildXml()
        {
            string sid;
            try { sid = WindowsIdentity.GetCurrent().User.Value; }
            catch { sid = Environment.UserName; }
            string exe = SecurityElement.Escape(Application.ExecutablePath);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" +
                "<Task version=\"1.4\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
                "  <RegistrationInfo><Description>Keytrace 键盘记录（管理员权限）</Description></RegistrationInfo>\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + sid + "</UserId></LogonTrigger></Triggers>\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\n" +
                "  <Settings>\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\n" +
                "    <StartWhenAvailable>true</StartWhenAvailable>\n" +
                "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\n" +
                "    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\n" +
                "    <Enabled>true</Enabled>\n" +
                "    <Hidden>false</Hidden>\n" +
                "    <RunOnlyIfIdle>false</RunOnlyIfIdle>\n" +
                "    <WakeToRun>false</WakeToRun>\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\n" +
                "    <Priority>7</Priority>\n" +
                "  </Settings>\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>--background</Arguments></Exec></Actions>\n" +
                "</Task>\n";
        }

        private static bool Schtasks(string args, out string error)
        {
            error = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(15000))
                    {
                        try { p.Kill(); } catch { }
                        error = "schtasks 超时";
                        return false;
                    }
                    if (p.ExitCode != 0)
                    {
                        error = (stderr + " " + stdout).Trim();
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
