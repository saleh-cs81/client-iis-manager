Imports System.IO
Imports System.Security.AccessControl
Imports System.Security.Principal

Namespace Core

    Public Enum FtpPermission
        ReadOnlyAccess = 0
        ReadWriteAccess = 1
    End Enum

    ''' <summary>
    ''' NTFS access control for the per-account folder. This is the real gate: IIS FTP
    ''' impersonates the Windows account, so even if the IIS authorization rules were
    ''' wrong, the file system would still refuse.
    ''' </summary>
    Public NotInheritable Class FolderAcl

        Private Const Inherit As InheritanceFlags = InheritanceFlags.ContainerInherit Or InheritanceFlags.ObjectInherit

        Private Sub New()
        End Sub

        Public Shared Function EnsureFolder(path As String) As Boolean
            If Directory.Exists(path) Then Return False
            Directory.CreateDirectory(path)
            Return True
        End Function

        Public Shared Function RightsFor(permission As FtpPermission) As FileSystemRights
            If permission = FtpPermission.ReadWriteAccess Then
                Return FileSystemRights.Modify Or FileSystemRights.Synchronize
            End If
            Return FileSystemRights.ReadAndExecute Or FileSystemRights.Synchronize
        End Function

        ''' <summary>
        ''' Replaces any existing explicit rules for this account with a single rule
        ''' matching the requested permission, inherited by everything underneath.
        ''' </summary>
        Public Shared Sub Grant(path As String, accountName As String, permission As FtpPermission)
            GrantRights(path, accountName, RightsFor(permission))
        End Sub

        ''' <summary>
        ''' Same as <see cref="Grant"/> but with explicit rights, for identities that are not
        ''' FTP accounts - application pool identities ("IIS AppPool\Name") and IIS_IUSRS.
        ''' </summary>
        Public Shared Sub GrantRights(path As String, accountName As String, rights As FileSystemRights)
            GrantRights(path, LocalUsers.ResolveAccount(accountName), rights)
        End Sub

        ''' <summary>
        ''' Overload taking an identity directly, for principals that have no resolvable
        ''' name - an application pool's virtual account before IIS has registered it.
        ''' </summary>
        Public Shared Sub GrantRights(path As String, identity As IdentityReference, rights As FileSystemRights)
            Dim info As New DirectoryInfo(path)
            Dim security = info.GetAccessControl(AccessControlSections.Access)

            security.PurgeAccessRules(identity)
            security.AddAccessRule(New FileSystemAccessRule(identity,
                                                            rights,
                                                            Inherit,
                                                            PropagationFlags.None,
                                                            AccessControlType.Allow))
            info.SetAccessControl(security)
        End Sub

        ''' <summary>Removes every explicit rule for the account. Safe if none exist.</summary>
        Public Shared Sub Revoke(path As String, accountName As String)
            If Not Directory.Exists(path) Then Return

            Dim info As New DirectoryInfo(path)
            Dim security = info.GetAccessControl(AccessControlSections.Access)
            Dim identity As IdentityReference

            Try
                identity = LocalUsers.ResolveAccount(accountName)
                security.PurgeAccessRules(identity)
            Catch ex As IdentityNotMappedException
                ' Account already deleted: its rules survive only as raw SIDs, which the
                ' caller cannot name any more. Nothing useful to purge.
                Return
            End Try

            info.SetAccessControl(security)
        End Sub

        ''' <summary>Describes the account's explicit rights on the folder, for display.</summary>
        Public Shared Function Describe(path As String, accountName As String) As String
            If Not Directory.Exists(path) Then Return "(folder missing)"

            Dim info As New DirectoryInfo(path)
            Dim security = info.GetAccessControl(AccessControlSections.Access)
            Dim wanted = accountName.ToLowerInvariant()
            Dim granted As FileSystemRights = 0
            Dim found = False

            For Each rule As FileSystemAccessRule In security.GetAccessRules(True, False, GetType(NTAccount))
                Dim name = rule.IdentityReference.Value.ToLowerInvariant()
                If Not (name = wanted OrElse name.EndsWith("\" & wanted, StringComparison.Ordinal)) Then Continue For
                If rule.AccessControlType <> AccessControlType.Allow Then Continue For
                granted = granted Or rule.FileSystemRights
                found = True
            Next

            If Not found Then Return "(no explicit rule)"
            If (granted And FileSystemRights.Write) = FileSystemRights.Write Then Return "Read/Write"
            Return "Read only"
        End Function

    End Class

End Namespace
