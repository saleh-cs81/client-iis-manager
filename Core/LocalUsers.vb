Imports System.DirectoryServices.AccountManagement
Imports System.Security.Principal

Namespace Core

    ''' <summary>Snapshot of a local Windows account, or a "does not exist" marker.</summary>
    Public NotInheritable Class LocalUserInfo
        Public Property Name As String
        Public Property Exists As Boolean
        Public Property Enabled As Boolean
        Public Property Description As String
        Public Property Sid As String
    End Class

    ''' <summary>
    ''' Create / delete / inspect local Windows accounts. FTP accounts are ordinary local
    ''' users, which is what makes the NTFS story simple: the FTP service impersonates the
    ''' real account, so a plain ACL on the folder is the whole access-control story.
    ''' </summary>
    Public NotInheritable Class LocalUsers

        Private Sub New()
        End Sub

        Private Shared Function MachineContext() As PrincipalContext
            Return New PrincipalContext(ContextType.Machine)
        End Function

        Public Shared Function Exists(userName As String) As Boolean
            Return Find(userName).Exists
        End Function

        Public Shared Function Find(userName As String) As LocalUserInfo
            Dim info As New LocalUserInfo With {.Name = userName, .Exists = False}
            Using ctx = MachineContext()
                Using user = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, userName)
                    If user Is Nothing Then Return info
                    info.Exists = True
                    info.Enabled = user.Enabled.GetValueOrDefault(False)
                    info.Description = user.Description
                    info.Sid = If(user.Sid Is Nothing, Nothing, user.Sid.Value)
                End Using
            End Using
            Return info
        End Function

        Public Shared Function ListAll() As List(Of LocalUserInfo)
            Dim result As New List(Of LocalUserInfo)()
            Using ctx = MachineContext()
                Using searcher As New PrincipalSearcher(New UserPrincipal(ctx))
                    For Each found In searcher.FindAll()
                        Dim user = TryCast(found, UserPrincipal)
                        If user Is Nothing Then Continue For
                        Using user
                            result.Add(New LocalUserInfo With {
                                .Name = user.SamAccountName,
                                .Exists = True,
                                .Enabled = user.Enabled.GetValueOrDefault(False),
                                .Description = user.Description,
                                .Sid = If(user.Sid Is Nothing, Nothing, user.Sid.Value)
                            })
                        End Using
                    Next
                End Using
            End Using
            Return result
        End Function

        ''' <summary>
        ''' Every local account keyed by name. One enumeration, one PrincipalContext -
        ''' calling <see cref="Find"/> per account opens a fresh machine store each time,
        ''' which dominates a list refresh once there are more than a handful of accounts.
        ''' </summary>
        Public Shared Function ListAllByName() As Dictionary(Of String, LocalUserInfo)
            Dim map As New Dictionary(Of String, LocalUserInfo)(StringComparer.OrdinalIgnoreCase)
            For Each user In ListAll()
                map(user.Name) = user
            Next
            Return map
        End Function

        ''' <summary>
        ''' Creates a local account intended purely for FTP: password never expires and the
        ''' user cannot change it (there is no interactive session in which they could).
        ''' </summary>
        Public Shared Sub Create(userName As String, password As String, description As String, log As Action(Of String))
            Using ctx = MachineContext()
                Dim user As New UserPrincipal(ctx)
                Using user
                    user.Name = userName
                    user.SamAccountName = userName
                    user.DisplayName = userName
                    user.Description = description
                    user.Enabled = True
                    user.PasswordNeverExpires = True
                    user.SetPassword(password)
                    user.Save()
                End Using
            End Using

            ' Setting this against the machine store is known to throw on some builds of
            ' Windows; it is hardening, not a requirement, so a failure is only a warning.
            Try
                Using ctx = MachineContext()
                    Using user = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, userName)
                        If user IsNot Nothing Then
                            user.UserCannotChangePassword = True
                            user.Save()
                        End If
                    End Using
                End Using
            Catch ex As Exception
                log?.Invoke("Warning: could not set 'user cannot change password' on " & userName & " - " & ex.Message)
            End Try
        End Sub

        Public Shared Sub SetPassword(userName As String, password As String)
            Using ctx = MachineContext()
                Using user = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, userName)
                    If user Is Nothing Then Throw New InvalidOperationException("Local account '" & userName & "' does not exist.")
                    user.SetPassword(password)
                    user.Save()
                End Using
            End Using
        End Sub

        Public Shared Sub SetEnabled(userName As String, enabled As Boolean)
            Using ctx = MachineContext()
                Using user = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, userName)
                    If user Is Nothing Then Throw New InvalidOperationException("Local account '" & userName & "' does not exist.")
                    user.Enabled = enabled
                    user.Save()
                End Using
            End Using
        End Sub

        Public Shared Sub Delete(userName As String)
            Using ctx = MachineContext()
                Using user = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, userName)
                    If user Is Nothing Then Return
                    user.Delete()
                End Using
            End Using
        End Sub

        ''' <summary>Creates the local group if missing. Returns True if it had to create it.</summary>
        Public Shared Function EnsureGroup(groupName As String, description As String) As Boolean
            Using ctx = MachineContext()
                Using existing = GroupPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, groupName)
                    If existing IsNot Nothing Then Return False
                End Using
                Dim group As New GroupPrincipal(ctx)
                Using group
                    group.Name = groupName
                    group.SamAccountName = groupName
                    group.Description = description
                    group.Save()
                End Using
            End Using
            Return True
        End Function

        Public Shared Sub AddToGroup(groupName As String, userName As String)
            Using ctx = MachineContext()
                Using group = GroupPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, groupName)
                    If group Is Nothing Then Throw New InvalidOperationException("Local group '" & groupName & "' does not exist.")
                    Using user = UserPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, userName)
                        If user Is Nothing Then Throw New InvalidOperationException("Local account '" & userName & "' does not exist.")
                        If Not group.Members.Contains(user) Then
                            group.Members.Add(user)
                            group.Save()
                        End If
                    End Using
                End Using
            End Using
        End Sub

        Public Shared Function GetGroupMembers(groupName As String) As List(Of String)
            Dim names As New List(Of String)()
            Using ctx = MachineContext()
                Using group = GroupPrincipal.FindByIdentity(ctx, IdentityType.SamAccountName, groupName)
                    If group Is Nothing Then Return names
                    For Each member In group.Members
                        Using member
                            names.Add(member.SamAccountName)
                        End Using
                    Next
                End Using
            End Using
            Return names
        End Function

        ''' <summary>
        ''' Resolves a name to an account this machine understands. Tries the machine domain
        ''' first (that is where local users and locally created groups live), then falls
        ''' back to an unqualified lookup, which is how BUILTIN groups such as
        ''' Administrators and Users resolve.
        ''' </summary>
        Public Shared Function ResolveAccount(accountName As String) As NTAccount
            ' Already qualified - "IIS AppPool\SiteName", "NT AUTHORITY\SYSTEM", "DOMAIN\user".
            If accountName.Contains("\") Then
                Dim qualified As New NTAccount(accountName)
                qualified.Translate(GetType(SecurityIdentifier))
                Return qualified
            End If

            Dim machineQualified As New NTAccount(Environment.MachineName, accountName)
            Try
                machineQualified.Translate(GetType(SecurityIdentifier))
                Return machineQualified
            Catch ex As IdentityNotMappedException
                Dim unqualified As New NTAccount(accountName)
                unqualified.Translate(GetType(SecurityIdentifier))
                Return unqualified
            End Try
        End Function

        Public Shared Function ResolveSid(accountName As String) As SecurityIdentifier
            Return DirectCast(ResolveAccount(accountName).Translate(GetType(SecurityIdentifier)), SecurityIdentifier)
        End Function

    End Class

End Namespace
