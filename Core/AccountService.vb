Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions

Namespace Core

    ''' <summary>One row in the accounts grid: IIS, Windows and NTFS state reconciled.</summary>
    Public NotInheritable Class FtpAccountView
        Public Property UserName As String
        Public Property PhysicalPath As String
        Public Property FtpPermission As String
        Public Property NtfsPermission As String
        Public Property WindowsAccount As String
        Public Property Problems As String

        ''' <summary>Where the directory sits under the site, e.g. "LocalUser/alice".</summary>
        Public Property RelativePath As String

        Public ReadOnly Property IsHealthy As Boolean
            Get
                Return String.IsNullOrEmpty(Problems)
            End Get
        End Property
    End Class

    ''' <summary>One refresh worth of data: what the grid shows and what the banner shows.</summary>
    Public NotInheritable Class FtpOverview
        Public Property Accounts As List(Of FtpAccountView)
        Public Property Warnings As List(Of String)
    End Class

    Public NotInheritable Class NewAccountRequest
        Public Property UserName As String
        Public Property Password As String
        Public Property PhysicalPath As String
        Public Property Permission As FtpPermission
        Public Property DenyInteractiveLogon As Boolean
    End Class

    ''' <summary>
    ''' Ties the three moving parts together: a local Windows account, an NTFS ACL on its
    ''' folder, and an IIS virtual directory plus authorization rule. Creation is
    ''' transactional - anything that fails part-way is rolled back so a failed attempt
    ''' does not leave a half-built account behind.
    ''' </summary>
    Public NotInheritable Class AccountService

        Public Const FtpUsersGroup As String = "FTPUsers"
        Public Const AccountDescription As String = "FTP account (FTP Account Manager)"

        Private Shared ReadOnly UserNamePattern As New Regex("^[A-Za-z0-9][A-Za-z0-9._-]{0,19}$", RegexOptions.Compiled)

        Private ReadOnly _log As Action(Of String)

        ' Explicit backing field, not an auto-property. VB identifiers are case-insensitive,
        ' so inside the constructor the parameter "siteName" shadows a property called
        ' "SiteName" - and "SiteName = siteName" silently assigns the parameter to itself,
        ' leaving the property empty for the life of the object. No warning, no error.
        Private ReadOnly _siteName As String

        Public Sub New(siteName As String, log As Action(Of String))
            If String.IsNullOrWhiteSpace(siteName) Then Throw New ArgumentException("A site name is required.", NameOf(siteName))
            _siteName = siteName
            _log = If(log, Sub(message As String)
                           End Sub)
        End Sub

        Public ReadOnly Property SiteName As String
            Get
                Return _siteName
            End Get
        End Property

#Region "Validation"

        ''' <summary>Returns an error message, or Nothing when the name is usable.</summary>
        Public Shared Function ValidateUserName(userName As String) As String
            If String.IsNullOrWhiteSpace(userName) Then Return "Enter a user name."
            If Not UserNamePattern.IsMatch(userName) Then
                Return "Use 1-20 characters: letters, digits, dot, underscore or hyphen, starting with a letter or digit."
            End If
            If userName.EndsWith(".", StringComparison.Ordinal) Then Return "The user name cannot end with a dot."
            Return Nothing
        End Function

        Public Shared Function ValidateFolder(folderPath As String) As String
            If String.IsNullOrWhiteSpace(folderPath) Then Return "Choose a folder for this account."
            If Not Path.IsPathRooted(folderPath) Then Return "Use a full path, for example D:\ftp\customer."
            Try
                Path.GetFullPath(folderPath)
            Catch ex As Exception
                Return "That path is not valid: " & ex.Message
            End Try
            Return Nothing
        End Function

        ''' <summary>Password that satisfies the default Windows complexity policy.</summary>
        Public Shared Function GeneratePassword(Optional length As Integer = 16) As String
            Const lower = "abcdefghijkmnopqrstuvwxyz"
            Const upper = "ABCDEFGHJKLMNPQRSTUVWXYZ"
            Const digits = "23456789"
            Const symbols = "!#$%*+-=?@"
            Dim all = lower & upper & digits & symbols

            If length < 8 Then length = 8
            Using rng = RandomNumberGenerator.Create()
                Dim characters As New List(Of Char) From {
                    PickChar(rng, lower), PickChar(rng, upper), PickChar(rng, digits), PickChar(rng, symbols)}
                While characters.Count < length
                    characters.Add(PickChar(rng, all))
                End While

                ' Fisher-Yates so the guaranteed characters are not always in front.
                For i = characters.Count - 1 To 1 Step -1
                    Dim j = NextIndex(rng, i + 1)
                    Dim swap = characters(i)
                    characters(i) = characters(j)
                    characters(j) = swap
                Next

                Return New String(characters.ToArray())
            End Using
        End Function

        Private Shared Function PickChar(rng As RandomNumberGenerator, alphabet As String) As Char
            Return alphabet(NextIndex(rng, alphabet.Length))
        End Function

        ''' <summary>Rejection sampling, so every index is equally likely.</summary>
        Private Shared Function NextIndex(rng As RandomNumberGenerator, exclusiveUpperBound As Integer) As Integer
            Dim buffer(3) As Byte
            Dim limit = UInteger.MaxValue - (UInteger.MaxValue Mod CUInt(exclusiveUpperBound)) - 1UI
            Do
                rng.GetBytes(buffer)
                Dim value = BitConverter.ToUInt32(buffer, 0)
                If value <= limit Then Return CInt(value Mod CUInt(exclusiveUpperBound))
            Loop
        End Function

#End Region

#Region "Read"

        ''' <summary>
        ''' Accounts and site warnings from a single IIS read and a single account
        ''' enumeration. Everything the grid shows comes out of this one call.
        ''' </summary>
        Public Function LoadOverview() As FtpOverview
            Dim snapshot = IisFtp.LoadSnapshot(SiteName)
            Dim users = LocalUsers.ListAllByName()

            Dim views As New List(Of FtpAccountView)()
            Dim managed = New HashSet(Of String)(snapshot.VirtualDirectories.Select(Function(v) v.Name),
                                                 StringComparer.OrdinalIgnoreCase)

            For Each vdir In snapshot.VirtualDirectories
                views.Add(BuildView(vdir.Name, vdir.PhysicalPath, vdir.RelativePath, vdir.IsLegacyLayout,
                                    users, snapshot.RulesFor(vdir.RelativePath)))
            Next

            ' Windows accounts we created that have lost their virtual directory still need
            ' to be visible, otherwise they are invisible logins nobody can clean up.
            For Each user In users.Values
                If managed.Contains(user.Name) Then Continue For
                If Not String.Equals(user.Description, AccountDescription, StringComparison.OrdinalIgnoreCase) Then Continue For
                views.Add(BuildView(user.Name, String.Empty, Nothing, False, users, Nothing))
            Next

            Return New FtpOverview With {
                .Accounts = views.OrderBy(Function(v) v.UserName, StringComparer.OrdinalIgnoreCase).ToList(),
                .Warnings = BuildWarnings(snapshot)
            }
        End Function

        Private Function BuildView(userName As String,
                                   physicalPath As String,
                                   relativePath As String,
                                   isLegacyLayout As Boolean,
                                   users As Dictionary(Of String, LocalUserInfo),
                                   authorizationRules As List(Of FtpAuthorizationRule)) As FtpAccountView
            Dim problems As New List(Of String)()
            Dim hasVirtualDirectory = Not String.IsNullOrEmpty(relativePath)

            Dim user As LocalUserInfo = Nothing
            If Not users.TryGetValue(userName, user) Then
                user = New LocalUserInfo With {.Name = userName, .Exists = False}
            End If

            Dim windowsState As String
            If Not user.Exists Then
                windowsState = "missing"
                problems.Add("no Windows account")
            ElseIf Not user.Enabled Then
                windowsState = "disabled"
                problems.Add("account disabled")
            Else
                windowsState = "enabled"
            End If

            If Not hasVirtualDirectory Then problems.Add("no FTP virtual directory")
            If isLegacyLayout Then
                problems.Add("directory is at the site root instead of " & IisFtp.IsolationContainer &
                             "\ - isolation cannot find it, so sign-in fails with 530; delete and re-create this account")
            End If

            Dim ftpPermission = "(none)"
            Dim rules = If(authorizationRules, New List(Of FtpAuthorizationRule)()).
                Where(Function(r) String.Equals(r.AccessType, "Allow", StringComparison.OrdinalIgnoreCase)).ToList()
            If rules.Count = 0 Then
                If hasVirtualDirectory Then problems.Add("no FTP authorization rule")
            Else
                ftpPermission = String.Join(" / ", rules.Select(Function(r) r.Permissions))
                If rules.Any(Function(r) Not String.Equals(r.Users, userName, StringComparison.OrdinalIgnoreCase)) Then
                    problems.Add("authorization rule grants other users")
                End If
            End If

            Dim ntfs = "(n/a)"
            If Not String.IsNullOrEmpty(physicalPath) Then
                If Not Directory.Exists(physicalPath) Then
                    ntfs = "(folder missing)"
                    problems.Add("folder does not exist")
                Else
                    ntfs = FolderAcl.Describe(physicalPath, userName)
                    If ntfs = "(no explicit rule)" Then problems.Add("no NTFS rule for this account")
                End If
            End If

            Return New FtpAccountView With {
                .UserName = userName,
                .PhysicalPath = physicalPath,
                .RelativePath = relativePath,
                .FtpPermission = ftpPermission,
                .NtfsPermission = ntfs,
                .WindowsAccount = windowsState,
                .Problems = String.Join("; ", problems)
            }
        End Function

        ''' <summary>Site-level conditions that would stop accounts from working at all.</summary>
        Private Function BuildWarnings(snapshot As FtpSiteSnapshot) As List(Of String)
            Dim warnings As New List(Of String)()
            Dim site = snapshot.Site
            If site Is Nothing Then
                warnings.Add("FTP site '" & SiteName & "' no longer exists.")
                Return warnings
            End If

            If Not site.IsIsolated Then
                warnings.Add("User isolation is '" & site.IsolationMode & "'. It must be '" & IisFtp.IsolateAllDirectories &
                             "' (User name directory) or accounts will not be confined to their folder.")
            End If
            If Not site.BasicAuthentication Then warnings.Add("Basic authentication is disabled, so no account can sign in.")

            If Not String.IsNullOrEmpty(site.RootPhysicalPath) Then
                Dim container = Path.Combine(Environment.ExpandEnvironmentVariables(site.RootPhysicalPath),
                                             IisFtp.IsolationContainer)
                If Not Directory.Exists(container) Then
                    warnings.Add("The " & IisFtp.IsolationContainer & " folder is missing from the site root (" &
                                 container & "). Isolated sign-in needs it; adding an account recreates it.")
                End If
            End If
            If site.AnonymousAuthentication Then warnings.Add("Anonymous authentication is enabled - anyone can connect without a password.")
            If String.Equals(site.ControlChannelPolicy, "SslAllow", StringComparison.OrdinalIgnoreCase) Then
                warnings.Add("FTPS is optional on the control channel, so passwords may travel in clear text.")
            End If

            If Not snapshot.PassivePorts.IsConfigured Then
                warnings.Add("No passive data port range is set. Set one and open it in the firewall, or passive transfers will fail through NAT.")
            End If

            Dim serviceStatus = IisFtp.FtpServiceStatus()
            If Not String.Equals(serviceStatus, "Running", StringComparison.OrdinalIgnoreCase) Then
                warnings.Add("The FTP service (FTPSVC) is " & serviceStatus & ".")
            End If

            Return warnings
        End Function

#End Region

#Region "Write"

        Public Sub CreateAccount(request As NewAccountRequest)
            Dim nameError = ValidateUserName(request.UserName)
            If nameError IsNot Nothing Then Throw New ArgumentException(nameError)
            Dim folderError = ValidateFolder(request.PhysicalPath)
            If folderError IsNot Nothing Then Throw New ArgumentException(folderError)
            If String.IsNullOrEmpty(request.Password) Then Throw New ArgumentException("Enter a password.")

            If LocalUsers.Exists(request.UserName) Then
                Throw New InvalidOperationException("A local Windows account named '" & request.UserName &
                                                    "' already exists. Choose another name, or delete that account first.")
            End If
            If IisFtp.ListVirtualDirectories(SiteName).
                Any(Function(v) String.Equals(v.Name, request.UserName, StringComparison.OrdinalIgnoreCase)) Then
                Throw New InvalidOperationException("Site '" & SiteName & "' already has a virtual directory named '" &
                                                    request.UserName & "'.")
            End If

            Dim fullPath = Path.GetFullPath(request.PhysicalPath)
            Dim undo As New List(Of Action)()

            Try
                LocalUsers.EnsureGroup(FtpUsersGroup, "FTP-only accounts created by FTP Account Manager.")

                LocalUsers.Create(request.UserName, request.Password, AccountDescription, _log)
                undo.Add(Sub() LocalUsers.Delete(request.UserName))
                _log("Created Windows account " & request.UserName & ".")

                LocalUsers.AddToGroup(FtpUsersGroup, request.UserName)

                If request.DenyInteractiveLogon Then
                    AccountRights.Grant(request.UserName, AccountRights.DenyInteractive, AccountRights.DenyRemoteInteractive)
                    _log("Denied console and RDP logon for " & request.UserName & ".")
                End If

                If FolderAcl.EnsureFolder(fullPath) Then
                    undo.Add(Sub() TryDeleteEmptyFolder(fullPath))
                    _log("Created folder " & fullPath & ".")
                End If

                FolderAcl.Grant(fullPath, request.UserName, request.Permission)
                undo.Add(Sub() FolderAcl.Revoke(fullPath, request.UserName))
                _log("Granted " & PermissionLabel(request.Permission) & " on " & fullPath & ".")

                IisFtp.AddAccountToSite(SiteName, request.UserName, fullPath, request.Permission)
                undo.Add(Sub() IisFtp.RemoveAccountFromSite(SiteName, request.UserName))
                _log("Added virtual directory /" & request.UserName & " to site " & SiteName & ".")

            Catch ex As Exception
                _log("Failed: " & ex.Message & " - rolling back.")
                RollBack(undo)
                Throw
            End Try
        End Sub

        Public Sub DeleteAccount(userName As String, deleteFolder As Boolean)
            Dim physicalPath = IisFtp.ListVirtualDirectories(SiteName).
                Where(Function(v) String.Equals(v.Name, userName, StringComparison.OrdinalIgnoreCase)).
                Select(Function(v) v.PhysicalPath).FirstOrDefault()

            ActivityLog.WriteDestructive("Deleting FTP account " & userName & " on site " & SiteName &
                                         " (folder " & If(physicalPath, "none") & ", delete folder = " & deleteFolder & ").")

            IisFtp.RemoveAccountFromSite(SiteName, userName)
            _log("Removed virtual directory and authorization rule for " & userName & ".")

            If Not String.IsNullOrEmpty(physicalPath) Then
                Try
                    FolderAcl.Revoke(physicalPath, userName)
                Catch ex As Exception
                    _log("Warning: could not clean up NTFS permissions on " & physicalPath & " - " & ex.Message)
                End Try
            End If

            Try
                AccountRights.Revoke(userName, AccountRights.DenyInteractive, AccountRights.DenyRemoteInteractive)
            Catch
                ' The account may already be gone, or never had the rights assigned.
            End Try

            LocalUsers.Delete(userName)
            _log("Deleted Windows account " & userName & ".")

            If Not deleteFolder OrElse String.IsNullOrEmpty(physicalPath) OrElse Not Directory.Exists(physicalPath) Then Return

            ' Checked again here rather than trusting the dialog. This is the last point
            ' before files are actually removed, and the UI is not the only caller.
            Dim blocked = SafetyGuard.BlockedReason(physicalPath)
            If blocked IsNot Nothing Then
                _log("REFUSED to delete " & physicalPath & ": " & blocked)
                ActivityLog.Write("Refused folder deletion of " & physicalPath & ": " & blocked)
                Return
            End If

            ActivityLog.WriteDestructive("Deleting folder " & physicalPath & " (FTP account " & userName & ").")
            SafetyGuard.DeleteFolder(physicalPath, _log)
        End Sub

        Public Sub ResetPassword(userName As String, password As String)
            LocalUsers.SetPassword(userName, password)
            _log("Reset the password for " & userName & ".")
        End Sub

        Public Sub SetEnabled(userName As String, enabled As Boolean)
            LocalUsers.SetEnabled(userName, enabled)
            _log(If(enabled, "Enabled ", "Disabled ") & userName & ".")
        End Sub

        Public Sub SetPermission(userName As String, physicalPath As String, permission As FtpPermission)
            If Not String.IsNullOrEmpty(physicalPath) AndAlso Directory.Exists(physicalPath) Then
                FolderAcl.Grant(physicalPath, userName, permission)
            End If

            ' Write the rule where the directory actually is, so an account still in the old
            ' layout is not given a rule at a location IIS never consults.
            Dim relativePath = IisFtp.ListVirtualDirectories(SiteName).
                Where(Function(v) String.Equals(v.Name, userName, StringComparison.OrdinalIgnoreCase)).
                Select(Function(v) v.RelativePath).
                FirstOrDefault()

            IisFtp.SetAccountPermission(SiteName,
                                        If(relativePath, IisFtp.IsolationContainer & "/" & userName),
                                        userName,
                                        permission)
            _log("Set " & userName & " to " & PermissionLabel(permission) & ".")
        End Sub

        Public Shared Function PermissionLabel(permission As FtpPermission) As String
            Return If(permission = FtpPermission.ReadWriteAccess, "Read/Write", "Read only")
        End Function

        Private Sub RollBack(undo As List(Of Action))
            For i = undo.Count - 1 To 0 Step -1
                Try
                    undo(i).Invoke()
                Catch ex As Exception
                    _log("Warning: rollback step failed - " & ex.Message)
                End Try
            Next
        End Sub

        ''' <summary>Only removes a folder this run created and left empty.</summary>
        Private Shared Sub TryDeleteEmptyFolder(path As String)
            If Not Directory.Exists(path) Then Return
            If Directory.EnumerateFileSystemEntries(path).Any() Then Return
            Directory.Delete(path)
        End Sub

#End Region

    End Class

End Namespace
