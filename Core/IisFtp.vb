Imports System.Globalization
Imports System.IO
Imports System.ServiceProcess
Imports Microsoft.Web.Administration

Namespace Core

    Public NotInheritable Class FtpSiteInfo
        Public Property Name As String
        Public Property Id As Long
        Public Property RootPhysicalPath As String
        Public Property Bindings As String
        Public Property IsolationMode As String
        Public Property BasicAuthentication As Boolean
        Public Property AnonymousAuthentication As Boolean
        Public Property ControlChannelPolicy As String
        Public Property DataChannelPolicy As String
        Public Property ExternalIp4Address As String
        Public Property State As String

        Public ReadOnly Property IsIsolated As Boolean
            Get
                Return String.Equals(IsolationMode, IisFtp.IsolateAllDirectories, StringComparison.OrdinalIgnoreCase)
            End Get
        End Property

        Public Overrides Function ToString() As String
            Return Name
        End Function
    End Class

    Public NotInheritable Class FtpVirtualDirectory
        Public Property Name As String
        Public Property PhysicalPath As String

        ''' <summary>Path under the site, without a leading slash: "LocalUser/alice".</summary>
        Public Property RelativePath As String

        ''' <summary>
        ''' True for a directory sitting straight under the site root instead of under
        ''' LocalUser. FTP user isolation cannot find those, so they never work.
        ''' </summary>
        Public Property IsLegacyLayout As Boolean
    End Class

    Public NotInheritable Class FtpAuthorizationRule
        Public Property AccessType As String
        Public Property Users As String
        Public Property Roles As String
        Public Property Permissions As String
    End Class

    Public NotInheritable Class PassivePortRange
        Public Property Low As Integer
        Public Property High As Integer

        Public ReadOnly Property IsConfigured As Boolean
            Get
                Return Low > 0 AndAlso High >= Low
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Everything the accounts list needs, read in a single pass.
    '''
    ''' Constructing a ServerManager re-parses applicationHost.config through COM, which on a
    ''' server with many sites costs far more than every other part of a refresh combined.
    ''' Reading one snapshot instead of querying per account turns N+3 of them into one.
    ''' </summary>
    Public NotInheritable Class FtpSiteSnapshot
        Public Property Site As FtpSiteInfo
        Public Property VirtualDirectories As List(Of FtpVirtualDirectory)
        Public Property PassivePorts As PassivePortRange

        ''' <summary>Authorization rules keyed by virtual directory relative path.</summary>
        Public Property AuthorizationRules As Dictionary(Of String, List(Of FtpAuthorizationRule))

        Public Sub New()
            VirtualDirectories = New List(Of FtpVirtualDirectory)()
            PassivePorts = New PassivePortRange()
            AuthorizationRules = New Dictionary(Of String, List(Of FtpAuthorizationRule))(StringComparer.OrdinalIgnoreCase)
        End Sub

        Public Function RulesFor(relativePath As String) As List(Of FtpAuthorizationRule)
            Dim rules As List(Of FtpAuthorizationRule) = Nothing
            If relativePath IsNot Nothing AndAlso AuthorizationRules.TryGetValue(relativePath, rules) Then Return rules
            Return New List(Of FtpAuthorizationRule)()
        End Function
    End Class

    ''' <summary>
    ''' Everything this tool does to IIS, through Microsoft.Web.Administration. Each public
    ''' method opens its own <see cref="ServerManager"/> and commits once, except
    ''' <see cref="AddAccountToSite"/> / <see cref="RemoveAccountFromSite"/>, which write the
    ''' virtual directory and its authorization rule together so an account is never half
    ''' configured in applicationHost.config.
    ''' </summary>
    Public NotInheritable Class IisFtp

        Public Const IsolateAllDirectories As String = "IsolateAllDirectories"

        ''' <summary>
        ''' The container FTP user isolation requires. With IsolateAllDirectories (and with
        ''' StartInUsersDirectory), IIS resolves a signed-in user's home directory to
        ''' "&lt;site root&gt;\LocalUser\&lt;user name&gt;" for local Windows accounts - NOT to
        ''' "&lt;site root&gt;\&lt;user name&gt;". A directory in the wrong place produces
        ''' "530 User cannot log in, home directory inaccessible" at sign-in.
        ''' Domain accounts would use "&lt;domain&gt;\&lt;user name&gt;" instead; this tool only
        ''' creates local accounts, so LocalUser is always correct here.
        ''' </summary>
        Public Const IsolationContainer As String = "LocalUser"

        ''' <summary>Schema order of ftpServer/userIsolation/@mode.</summary>
        Private Shared ReadOnly IsolationModeNames As String() = {
            "None", "StartInUsersDirectory", "IsolateRootDirectoryOnly",
            "IsolateAllDirectories", "ActiveDirectory", "Custom"}

        ''' <summary>Schema order of ftpServer/security/ssl/@controlChannelPolicy and @dataChannelPolicy.</summary>
        Private Shared ReadOnly SslPolicyNames As String() = {
            "SslAllow", "SslRequire", "SslRequireCredentialsOnly"}

        Private Sub New()
        End Sub

#Region "Availability"

        Public Shared ReadOnly Property ApplicationHostConfigPath As String
            Get
                Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                                    "system32", "inetsrv", "config", "applicationHost.config")
            End Get
        End Property

        Public Shared Function IsIisInstalled() As Boolean
            Return File.Exists(ApplicationHostConfigPath)
        End Function

        ''' <summary>
        ''' True when the FTP role service is present: without it the system.ftpServer
        ''' configuration section is simply not declared and every call here would fail.
        ''' </summary>
        Public Shared Function IsFtpRoleInstalled() As Boolean
            If Not IsIisInstalled() Then Return False
            Try
                Using manager As New ServerManager()
                    manager.GetApplicationHostConfiguration().GetSection("system.ftpServer/firewallSupport")
                End Using
                Return True
            Catch
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Which Microsoft.Web.Administration actually loaded. IIS installs its own copy in
        ''' the GAC under the same strong name as the one shipped beside the exe, and the GAC
        ''' wins - so the build running is not necessarily the build compiled against.
        ''' </summary>
        Public Shared Function DescribeManagementAssembly() As String
            Dim assembly = GetType(ServerManager).Assembly
            Dim fileVersion = "unknown"
            Try
                fileVersion = Diagnostics.FileVersionInfo.GetVersionInfo(assembly.Location).FileVersion
            Catch
            End Try

            Return "Microsoft.Web.Administration " & assembly.GetName().Version.ToString() &
                   " (file " & fileVersion & ") loaded from " &
                   If(assembly.GlobalAssemblyCache, "the GAC", assembly.Location)
        End Function

        Public Shared Function FtpServiceStatus() As String
            Try
                Using service As New ServiceController("FTPSVC")
                    Return service.Status.ToString()
                End Using
            Catch
                Return "not installed"
            End Try
        End Function

        Public Shared Sub RestartFtpService()
            Using service As New ServiceController("FTPSVC")
                Dim wait = TimeSpan.FromSeconds(30)
                If service.Status <> ServiceControllerStatus.Stopped Then
                    service.Stop()
                    service.WaitForStatus(ServiceControllerStatus.Stopped, wait)
                End If
                service.Start()
                service.WaitForStatus(ServiceControllerStatus.Running, wait)
            End Using
        End Sub

#End Region

#Region "Sites"

        Public Shared Function ListFtpSites() As List(Of FtpSiteInfo)
            Dim sites As New List(Of FtpSiteInfo)()
            Using manager As New ServerManager()
                For Each site As Site In manager.Sites
                    If Not HasFtpBinding(site) Then Continue For
                    sites.Add(ReadSiteInfo(site))
                Next
            End Using
            Return sites
        End Function

        Public Shared Function GetSite(siteName As String) As FtpSiteInfo
            Using manager As New ServerManager()
                Dim site = FindSite(manager, siteName)
                If site Is Nothing Then Return Nothing
                Return ReadSiteInfo(site)
            End Using
        End Function

        ' The string indexers on SiteCollection / ApplicationCollection / VirtualDirectoryCollection
        ' validate their argument, and that validation differs between the Microsoft.Web.Administration
        ' shipped here and the copy IIS puts in the GAC (which wins at load time, because both are
        ' strong-named with the same identity). IIS 10's copy raises "Invalid site name" where the
        ' NuGet build simply returns null. Plain enumeration behaves the same on every version.

        Friend Shared Function FindSite(manager As ServerManager, siteName As String) As Site
            If String.IsNullOrEmpty(siteName) Then Return Nothing
            For Each candidate As Site In manager.Sites
                If String.Equals(candidate.Name, siteName, StringComparison.OrdinalIgnoreCase) Then Return candidate
            Next
            Return Nothing
        End Function

        Friend Shared Function FindRootApplication(site As Site) As Microsoft.Web.Administration.Application
            If site Is Nothing Then Return Nothing
            For Each app As Microsoft.Web.Administration.Application In site.Applications
                If app.Path = "/" Then Return app
            Next
            Return Nothing
        End Function

        Friend Shared Function FindVirtualDirectory(app As Microsoft.Web.Administration.Application,
                                                     vdirPath As String) As VirtualDirectory
            If app Is Nothing Then Return Nothing
            For Each vdir As VirtualDirectory In app.VirtualDirectories
                If String.Equals(vdir.Path, vdirPath, StringComparison.OrdinalIgnoreCase) Then Return vdir
            Next
            Return Nothing
        End Function

        Private Shared Function HasFtpBinding(site As Site) As Boolean
            For Each binding As Binding In site.Bindings
                If String.Equals(binding.Protocol, "ftp", StringComparison.OrdinalIgnoreCase) Then Return True
            Next
            Return False
        End Function

        Private Shared Function ReadSiteInfo(site As Site) As FtpSiteInfo
            Dim ftpServer = site.GetChildElement("ftpServer")
            Dim security = ftpServer.GetChildElement("security")
            Dim authentication = security.GetChildElement("authentication")
            Dim ssl = security.GetChildElement("ssl")

            Dim info As New FtpSiteInfo With {
                .Name = site.Name,
                .Id = site.Id,
                .RootPhysicalPath = TryGetRootPath(site),
                .Bindings = String.Join(", ", site.Bindings.
                    Where(Function(b) String.Equals(b.Protocol, "ftp", StringComparison.OrdinalIgnoreCase)).
                    Select(Function(b) b.BindingInformation)),
                .IsolationMode = ReadEnum(ftpServer.GetChildElement("userIsolation"), "mode", IsolationModeNames),
                .BasicAuthentication = ReadBool(authentication.GetChildElement("basicAuthentication"), "enabled"),
                .AnonymousAuthentication = ReadBool(authentication.GetChildElement("anonymousAuthentication"), "enabled"),
                .ControlChannelPolicy = ReadEnum(ssl, "controlChannelPolicy", SslPolicyNames),
                .DataChannelPolicy = ReadEnum(ssl, "dataChannelPolicy", SslPolicyNames),
                .ExternalIp4Address = ReadString(ftpServer.GetChildElement("firewallSupport"), "externalIp4Address")
            }

            Try
                info.State = site.State.ToString()
            Catch
                info.State = "unknown"
            End Try

            Return info
        End Function

        Private Shared Function TryGetRootPath(site As Site) As String
            Try
                Dim root = FindVirtualDirectory(FindRootApplication(site), "/")
                Return If(root Is Nothing, String.Empty, root.PhysicalPath)
            Catch
                Return String.Empty
            End Try
        End Function

        ''' <summary>Creates a new FTP site. <paramref name="bindingInformation"/> is "ip:port:host", e.g. "*:21:".</summary>
        Public Shared Sub CreateFtpSite(siteName As String, physicalPath As String, bindingInformation As String)
            Directory.CreateDirectory(physicalPath)
            Using manager As New ServerManager()
                If FindSite(manager, siteName) IsNot Nothing Then
                    Throw New InvalidOperationException("A site named '" & siteName & "' already exists.")
                End If
                Dim site = manager.Sites.Add(siteName, "ftp", bindingInformation, physicalPath)
                site.ServerAutoStart = True
                manager.CommitChanges()
            End Using
        End Sub

        ''' <summary>
        ''' Puts the site into the shape this tool expects: per-user isolation, basic
        ''' authentication on, anonymous off.
        ''' </summary>
        Public Shared Sub ApplySiteSettings(siteName As String,
                                            isolationMode As String,
                                            basicAuthentication As Boolean,
                                            anonymousAuthentication As Boolean,
                                            controlChannelPolicy As String,
                                            dataChannelPolicy As String,
                                            externalIp4Address As String,
                                            log As Action(Of String))
            Using manager As New ServerManager()
                Dim site = RequireSite(manager, siteName)
                Dim ftpServer = site.GetChildElement("ftpServer")
                Dim security = ftpServer.GetChildElement("security")
                Dim authentication = security.GetChildElement("authentication")
                Dim ssl = security.GetChildElement("ssl")

                ftpServer.GetChildElement("userIsolation")("mode") = isolationMode
                authentication.GetChildElement("basicAuthentication")("enabled") = basicAuthentication
                authentication.GetChildElement("anonymousAuthentication")("enabled") = anonymousAuthentication
                ssl("controlChannelPolicy") = controlChannelPolicy
                ssl("dataChannelPolicy") = dataChannelPolicy
                ftpServer.GetChildElement("firewallSupport")("externalIp4Address") = If(externalIp4Address, String.Empty)

                ' Lets clients sign in as "alice" rather than "SERVER\alice". Not present in
                ' every FTP schema version, so treat a failure here as cosmetic.
                Try
                    authentication.GetChildElement("basicAuthentication")("defaultLogonDomain") = Environment.MachineName
                Catch ex As Exception
                    log?.Invoke("Note: could not set defaultLogonDomain - clients may need to log in as " &
                                Environment.MachineName & "\username. (" & ex.Message & ")")
                End Try

                manager.CommitChanges()
            End Using
        End Sub

#End Region

#Region "Passive port range"

        Public Shared Function GetPassivePortRange() As PassivePortRange
            Using manager As New ServerManager()
                Dim section = manager.GetApplicationHostConfiguration().GetSection("system.ftpServer/firewallSupport")
                Return New PassivePortRange With {
                    .Low = ReadInt(section, "lowDataChannelPort"),
                    .High = ReadInt(section, "highDataChannelPort")
                }
            End Using
        End Function

        ''' <summary>
        ''' Server-wide passive data port range. Pass 0/0 to hand port selection back to
        ''' Windows. Requires an FTPSVC restart to take effect.
        ''' </summary>
        Public Shared Sub SetPassivePortRange(low As Integer, high As Integer)
            If low <> 0 OrElse high <> 0 Then
                If low < 1025 OrElse high > 65535 OrElse high < low Then
                    Throw New ArgumentException("Passive port range must be between 1025 and 65535, with low <= high.")
                End If
            End If

            Using manager As New ServerManager()
                Dim section = manager.GetApplicationHostConfiguration().GetSection("system.ftpServer/firewallSupport")
                section("lowDataChannelPort") = CLng(low)
                section("highDataChannelPort") = CLng(high)
                manager.CommitChanges()
            End Using
        End Sub

#End Region

#Region "Accounts (virtual directory + authorization rule)"

        Public Shared Function ListVirtualDirectories(siteName As String) As List(Of FtpVirtualDirectory)
            Dim result As New List(Of FtpVirtualDirectory)()
            Using manager As New ServerManager()
                CollectVirtualDirectories(FindSite(manager, siteName), result)
            End Using
            Return result
        End Function

        ''' <summary>
        ''' One ServerManager, one pass: site settings, account directories, their
        ''' authorization rules and the passive port range. Used by every list refresh.
        ''' </summary>
        Public Shared Function LoadSnapshot(siteName As String) As FtpSiteSnapshot
            Dim snapshot As New FtpSiteSnapshot()

            Using manager As New ServerManager()
                Dim site = FindSite(manager, siteName)
                If site Is Nothing Then Return snapshot

                snapshot.Site = ReadSiteInfo(site)
                CollectVirtualDirectories(site, snapshot.VirtualDirectories)

                Dim config = manager.GetApplicationHostConfiguration()
                For Each entry In snapshot.VirtualDirectories
                    snapshot.AuthorizationRules(entry.RelativePath) = ReadAuthorizationRules(config, siteName, entry.RelativePath)
                Next

                Try
                    Dim section = config.GetSection("system.ftpServer/firewallSupport")
                    snapshot.PassivePorts = New PassivePortRange With {
                        .Low = ReadInt(section, "lowDataChannelPort"),
                        .High = ReadInt(section, "highDataChannelPort")
                    }
                Catch
                    ' Section not declared by this machine's FTP schema version.
                End Try
            End Using

            Return snapshot
        End Function

        Private Shared Sub CollectVirtualDirectories(site As Site, into As List(Of FtpVirtualDirectory))
            Dim rootApp = FindRootApplication(site)
            If rootApp Is Nothing Then Return

            For Each vdir As VirtualDirectory In rootApp.VirtualDirectories
                Dim segments = vdir.Path.Trim("/"c).Split("/"c)

                If segments.Length = 2 AndAlso
                   String.Equals(segments(0), IsolationContainer, StringComparison.OrdinalIgnoreCase) Then
                    ' The correct layout: /LocalUser/<user>.
                    into.Add(New FtpVirtualDirectory With {
                        .Name = segments(1),
                        .PhysicalPath = vdir.PhysicalPath,
                        .RelativePath = IsolationContainer & "/" & segments(1),
                        .IsLegacyLayout = False
                    })
                ElseIf segments.Length = 1 AndAlso segments(0).Length > 0 AndAlso
                       Not String.Equals(segments(0), IsolationContainer, StringComparison.OrdinalIgnoreCase) Then
                    ' Straight under the site root - isolation will never find it, but it
                    ' has to be listed so it can be seen and cleaned up.
                    into.Add(New FtpVirtualDirectory With {
                        .Name = segments(0),
                        .PhysicalPath = vdir.PhysicalPath,
                        .RelativePath = segments(0),
                        .IsLegacyLayout = True
                    })
                End If
            Next
        End Sub

        ''' <summary><paramref name="relativePath"/> is e.g. "LocalUser/alice".</summary>
        Public Shared Function GetAuthorizationRules(siteName As String, relativePath As String) As List(Of FtpAuthorizationRule)
            Using manager As New ServerManager()
                Return ReadAuthorizationRules(manager.GetApplicationHostConfiguration(), siteName, relativePath)
            End Using
        End Function

        Private Shared Function ReadAuthorizationRules(config As Configuration,
                                                       siteName As String,
                                                       relativePath As String) As List(Of FtpAuthorizationRule)
            Dim rules As New List(Of FtpAuthorizationRule)()

            Dim section As ConfigurationSection
            Try
                section = config.GetSection("system.ftpServer/security/authorization", LocationOf(siteName, relativePath))
            Catch
                Return rules
            End Try

            For Each element As ConfigurationElement In section.GetCollection()
                rules.Add(New FtpAuthorizationRule With {
                    .AccessType = ReadEnum(element, "accessType", New String() {"Allow", "Deny"}),
                    .Users = ReadString(element, "users"),
                    .Roles = ReadString(element, "roles"),
                    .Permissions = ReadPermissions(element, "permissions")
                })
            Next
            Return rules
        End Function

        ''' <summary>
        ''' Creates (or updates) the account's virtual directory and the single Allow rule
        ''' that grants only that user access to it. Both writes land in one commit.
        ''' </summary>
        Public Shared Sub AddAccountToSite(siteName As String,
                                           userName As String,
                                           physicalPath As String,
                                           permission As FtpPermission)
            Using manager As New ServerManager()
                Dim rootApp = FindRootApplication(RequireSite(manager, siteName))
                If rootApp Is Nothing Then Throw New InvalidOperationException("Site '" & siteName & "' has no root application.")

                EnsureIsolationContainer(rootApp)

                ' An earlier version of this tool put the directory at /<user>. Drop it, or
                ' the site keeps a dead entry that shadows nothing and confuses the listing.
                Dim legacy = FindVirtualDirectory(rootApp, "/" & userName)
                If legacy IsNot Nothing Then rootApp.VirtualDirectories.Remove(legacy)

                Dim vdirPath = AccountVirtualPath(userName)
                Dim vdir = FindVirtualDirectory(rootApp, vdirPath)
                If vdir Is Nothing Then
                    rootApp.VirtualDirectories.Add(vdirPath, physicalPath)
                Else
                    vdir.PhysicalPath = physicalPath
                End If

                Dim config = manager.GetApplicationHostConfiguration()
                ClearAuthorizationRules(config, siteName, userName)
                WriteAuthorizationRule(config, siteName, IsolationContainer & "/" & userName, userName, permission)
                manager.CommitChanges()
            End Using
        End Sub

        Public Shared Sub RemoveAccountFromSite(siteName As String, userName As String)
            Using manager As New ServerManager()
                Dim site = FindSite(manager, siteName)
                If site Is Nothing Then Return

                Dim rootApp = FindRootApplication(site)
                If rootApp IsNot Nothing Then
                    ' Both layouts, so an account created by an older build still cleans up.
                    For Each candidate In New String() {AccountVirtualPath(userName), "/" & userName}
                        Dim vdir = FindVirtualDirectory(rootApp, candidate)
                        If vdir IsNot Nothing Then rootApp.VirtualDirectories.Remove(vdir)
                    Next
                End If

                ClearAuthorizationRules(manager.GetApplicationHostConfiguration(), siteName, userName)
                manager.CommitChanges()
            End Using
        End Sub

        ''' <summary><paramref name="relativePath"/> comes from the listing, e.g. "LocalUser/alice".</summary>
        Public Shared Sub SetAccountPermission(siteName As String,
                                               relativePath As String,
                                               userName As String,
                                               permission As FtpPermission)
            Using manager As New ServerManager()
                WriteAuthorizationRule(manager.GetApplicationHostConfiguration(), siteName, relativePath, userName, permission)
                manager.CommitChanges()
            End Using
        End Sub

        Private Shared Function AccountVirtualPath(userName As String) As String
            Return "/" & IsolationContainer & "/" & userName
        End Function

        ''' <summary>
        ''' IIS resolves the isolated home directory by walking the site tree, so the
        ''' LocalUser level has to exist on disk even when the account's own directory is
        ''' virtual and lives somewhere else entirely.
        ''' </summary>
        Private Shared Sub EnsureIsolationContainer(rootApp As Microsoft.Web.Administration.Application)
            Dim root = FindVirtualDirectory(rootApp, "/")
            If root Is Nothing OrElse String.IsNullOrEmpty(root.PhysicalPath) Then Return

            Dim expanded = Environment.ExpandEnvironmentVariables(root.PhysicalPath)
            Directory.CreateDirectory(Path.Combine(expanded, IsolationContainer))
        End Sub

        Private Shared Sub WriteAuthorizationRule(config As Configuration,
                                                  siteName As String,
                                                  relativePath As String,
                                                  userName As String,
                                                  permission As FtpPermission)
            Dim section = config.GetSection("system.ftpServer/security/authorization", LocationOf(siteName, relativePath))
            Dim collection = section.GetCollection()
            collection.Clear()

            Dim rule = collection.CreateElement("add")
            rule("accessType") = "Allow"
            rule("users") = userName
            rule("permissions") = If(permission = FtpPermission.ReadWriteAccess, "Read, Write", "Read")
            collection.Add(rule)
        End Sub

        ''' <summary>Clears rules at both the current and the legacy location for an account.</summary>
        Private Shared Sub ClearAuthorizationRules(config As Configuration, siteName As String, userName As String)
            For Each relativePath In New String() {IsolationContainer & "/" & userName, userName}
                Dim location = LocationOf(siteName, relativePath)
                Try
                    config.GetSection("system.ftpServer/security/authorization", location).GetCollection().Clear()
                Catch
                    ' No rules at that location; nothing to clear.
                End Try
                Try
                    config.RemoveLocationPath(location)
                Catch
                    ' Location tag was not present.
                End Try
            Next
        End Sub

        Private Shared Function LocationOf(siteName As String, relativePath As String) As String
            Return siteName & "/" & relativePath
        End Function

        Private Shared Function RequireSite(manager As ServerManager, siteName As String) As Site
            Dim site = FindSite(manager, siteName)
            If site Is Nothing Then Throw New InvalidOperationException("FTP site '" & siteName & "' was not found.")
            Return site
        End Function

#End Region

#Region "Attribute readers"

        ' Microsoft.Web.Administration hands back enum attributes as either the schema name
        ' or its numeric index depending on how the value got into applicationHost.config,
        ' so every read goes through these.

        Private Shared Function ReadEnum(element As ConfigurationElement, attribute As String, names As String()) As String
            Dim raw = ReadRaw(element, attribute)
            If raw Is Nothing Then Return String.Empty

            Dim text = TryCast(raw, String)
            If text IsNot Nothing Then Return text

            Dim index = Convert.ToInt32(raw, CultureInfo.InvariantCulture)
            If index >= 0 AndAlso index < names.Length Then Return names(index)
            Return index.ToString(CultureInfo.InvariantCulture)
        End Function

        Private Shared Function ReadPermissions(element As ConfigurationElement, attribute As String) As String
            Dim raw = ReadRaw(element, attribute)
            If raw Is Nothing Then Return String.Empty

            Dim text = TryCast(raw, String)
            If text IsNot Nothing Then Return text

            Dim flags = Convert.ToInt32(raw, CultureInfo.InvariantCulture)
            Dim parts As New List(Of String)()
            If (flags And 1) = 1 Then parts.Add("Read")
            If (flags And 2) = 2 Then parts.Add("Write")
            Return String.Join(", ", parts)
        End Function

        Private Shared Function ReadBool(element As ConfigurationElement, attribute As String) As Boolean
            Dim raw = ReadRaw(element, attribute)
            If raw Is Nothing Then Return False
            Return Convert.ToBoolean(raw, CultureInfo.InvariantCulture)
        End Function

        Private Shared Function ReadInt(element As ConfigurationElement, attribute As String) As Integer
            Dim raw = ReadRaw(element, attribute)
            If raw Is Nothing Then Return 0
            Return Convert.ToInt32(raw, CultureInfo.InvariantCulture)
        End Function

        Private Shared Function ReadString(element As ConfigurationElement, attribute As String) As String
            Dim raw = ReadRaw(element, attribute)
            Return If(raw Is Nothing, String.Empty, Convert.ToString(raw, CultureInfo.InvariantCulture))
        End Function

        Private Shared Function ReadRaw(element As ConfigurationElement, attribute As String) As Object
            Try
                Return element.GetAttributeValue(attribute)
            Catch
                ' Attribute not defined by this machine's FTP schema version.
                Return Nothing
            End Try
        End Function

#End Region

    End Class

End Namespace
