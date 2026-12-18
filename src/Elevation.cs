using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Radeoner
{
    internal static class Elevation
    {
        private static readonly SecurityIdentifier Administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        private static readonly SecurityIdentifier SystemAccount = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        internal static bool IsAdministrator
        {
            get { using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(Administrators); }
        }
        internal static string UserSid
        {
            get { using (var identity = WindowsIdentity.GetCurrent()) return identity.User.Value; }
        }
        private static string Root
        {
            get
            {
                string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (string.IsNullOrEmpty(programFiles)) throw new DirectoryNotFoundException("Program Files");
                return Path.Combine(programFiles, "Radeoner");
            }
        }
        internal static string UserDirectory(bool create)
        {
            if (create && !Directory.Exists(Root))
                CreateDirectory(Root, new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null));
            if (!Directory.Exists(Root)) return null;
            VerifyDirectory(Root);
            string directory = Path.Combine(Root, UserSid);
            if (create && !Directory.Exists(directory)) CreateDirectory(directory, new SecurityIdentifier(UserSid));
            if (!Directory.Exists(directory)) return null;
            VerifyDirectory(directory);
            return directory;
        }
        private static void CreateDirectory(string path, SecurityIdentifier reader)
        {
            var security = new DirectorySecurity();
            security.SetOwner(Administrators);
            security.SetAccessRuleProtection(true, false);
            var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(Administrators, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(SystemAccount, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(reader, FileSystemRights.ReadAndExecute, inheritance, PropagationFlags.None, AccessControlType.Allow));
            Directory.CreateDirectory(path, security);
        }
        private static void VerifyDirectory(string directory)
        {
            UpdateInstall.NoReparse(directory);
            var security = Directory.GetAccessControl(directory, AccessControlSections.Access | AccessControlSections.Owner);
            var owner = (SecurityIdentifier)security.GetOwner(typeof(SecurityIdentifier));
            if (!owner.Equals(Administrators) && !owner.Equals(SystemAccount))
                throw new UnauthorizedAccessException(directory);
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (rule.AccessControlType == AccessControlType.Allow
                    && !rule.IdentityReference.Equals(Administrators) && !rule.IdentityReference.Equals(SystemAccount)
                    && (rule.FileSystemRights & (FileSystemRights.Write | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
                        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) != 0)
                    throw new UnauthorizedAccessException(directory);
        }
        internal static int Launch(string executable, string arguments)
        {
            try
            {
                using (var child = Process.Start(new ProcessStartInfo(executable, arguments)
                {
                    UseShellExecute = true, Verb = IsAdministrator ? "open" : "runas",
                    WorkingDirectory = Environment.SystemDirectory
                }))
                    return child == null ? 1 : 0;
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223) Diagnostics.Log("administrator startup", ex);
                return ex.NativeErrorCode;
            }
        }
    }
}
