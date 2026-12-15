Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Security.AccessControl
Imports System.Security.Cryptography
Imports System.Security.Principal
Imports System.Text
Imports Microsoft.Web.Administration

Namespace Core

    Public NotInheritable Class WebSiteInfo
        Public Property Name As String
        Public Property Id As Long
        Public Property State As String
        Public Property Bindings As String
        Public Property PhysicalPath As String
        Public Property ApplicationPool As String
        Public Property ManagedRuntime As String

        Public Overrides Function ToString() As String
            Return Name
        End Function
    End Class

    Public NotInheritable Class NewWebSiteRequest
        Public Property SiteName As String
        Public Property PhysicalPath As String
        Public Property IpAddress As String
        Public Property Port As Integer
        Public Property HostName As String
        Public Property ApplicationPoolName As String
        Public Property ManagedRuntimeVersion As String
        Public Property GrantApplicationPoolAccess As Boolean

        ''' <summary>IIS binding information: "ip:port:host".</summary>
        Public ReadOnly Property BindingInformation As String
            Get
                Dim address = If(String.IsNullOrWhiteSpace(IpAddress), "*", IpAddress.Trim())
                Return address & ":" & Port & ":" & If(HostName, String.Empty).Trim()
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Web site provisioning: an HTTP site, its own application pool, and read access for
    ''' that pool's identity on the content folder.
    ''' </summary>
    Public NotInheritable Class IisWeb

        ''' <summary>Application pools run as "IIS AppPool\&lt;pool name&gt;" - a virtual account
        ''' that exists only while the pool does, and the identity NTFS rules must name.</summary>
        Public Const ApplicationPoolIdentityPrefix As String = "IIS AppPool\"

        Public Shared ReadOnly RuntimeVersions As String() = {"v4.0", "v2.0", ""}

        Private Sub New()
        End Sub

#Region "Read"

        Public Shared Function ListWebSites() As List(Of WebSiteInfo)
            Dim sites As New List(Of WebSiteInfo)()
            Using manager As New ServerManager()
                For Each site As Site In manager.Sites
                    Dim webBindings = site.Bindings.
                        Where(Function(b) b.Protocol = "http" OrElse b.Protocol = "https").ToList()
                    If webBindings.Count = 0 Then Continue For

                    Dim rootApp = IisFtp.FindRootApplication(site)
                    Dim poolName = If(rootApp Is Nothing, String.Empty, rootApp.ApplicationPoolName)

                    Dim info As New WebSiteInfo With {
                        .Name = site.Name,
                        .Id = site.Id,
                        .Bindings = String.Join(", ", webBindings.Select(Function(b) b.Protocol & " " & b.BindingInformation)),
                        .PhysicalPath = RootPhysicalPath(site),
                        .ApplicationPool = poolName,
                        .ManagedRuntime = DescribeRuntime(manager, poolName)
                    }

                    Try
                        info.State = site.State.ToString()
                    Catch
                        info.State = "unknown"
                    End Try

                    sites.Add(info)
                Next
            End Using
            Return sites.OrderBy(Function(s) s.Name, StringComparer.OrdinalIgnoreCase).ToList()
        End Function

        Public Shared Function ListApplicationPools() As List(Of String)
            Dim pools As New List(Of String)()
            Using manager As New ServerManager()
                For Each pool As ApplicationPool In manager.ApplicationPools
                    pools.Add(pool.Name)
                Next
            End Using
            Return pools.OrderBy(Function(p) p, StringComparer.OrdinalIgnoreCase).ToList()
        End Function

        Private Shared Function RootPhysicalPath(site As Site) As String
            Try
                Dim root = IisFtp.FindVirtualDirectory(IisFtp.FindRootApplication(site), "/")
                Return If(root Is Nothing, String.Empty, root.PhysicalPath)
            Catch
                Return String.Empty
            End Try
        End Function

        Private Shared Function DescribeRuntime(manager As ServerManager, poolName As String) As String
            If String.IsNullOrEmpty(poolName) Then Return String.Empty
            Dim pool = FindApplicationPool(manager, poolName)
            If pool Is Nothing Then Return String.Empty
            If String.IsNullOrEmpty(pool.ManagedRuntimeVersion) Then Return "No Managed Code"
            Return pool.ManagedRuntimeVersion & " " & pool.ManagedPipelineMode.ToString()
        End Function

        Private Shared Function FindApplicationPool(manager As ServerManager, poolName As String) As ApplicationPool
            If String.IsNullOrEmpty(poolName) Then Return Nothing
            For Each pool As ApplicationPool In manager.ApplicationPools
                If String.Equals(pool.Name, poolName, StringComparison.OrdinalIgnoreCase) Then Return pool
            Next
            Return Nothing
        End Function

#End Region

#Region "Write"

        Public Shared Sub CreateWebSite(request As NewWebSiteRequest, log As Action(Of String))
            If String.IsNullOrWhiteSpace(request.SiteName) Then Throw New ArgumentException("Enter a site name.")
            If String.IsNullOrWhiteSpace(request.PhysicalPath) OrElse Not Path.IsPathRooted(request.PhysicalPath) Then
                Throw New ArgumentException("Enter a full path for the content folder, for example C:\inetpub\contoso.")
            End If
            If request.Port < 1 OrElse request.Port > 65535 Then Throw New ArgumentException("The port must be between 1 and 65535.")

            Dim fullPath = Path.GetFullPath(request.PhysicalPath)
            Dim poolName = If(String.IsNullOrWhiteSpace(request.ApplicationPoolName), request.SiteName, request.ApplicationPoolName.Trim())
            Dim createdFolder = False
            Dim createdPool = False

            Using manager As New ServerManager()
                If IisFtp.FindSite(manager, request.SiteName) IsNot Nothing Then
                    Throw New InvalidOperationException("A site named '" & request.SiteName & "' already exists.")
                End If
                AssertBindingIsFree(manager, request.BindingInformation)

                createdFolder = Not Directory.Exists(fullPath)
                Directory.CreateDirectory(fullPath)
                If createdFolder Then log?.Invoke("Created folder " & fullPath & ".")

                ' Permissions first: the pool SID is computed, not looked up, so this does not
                ' need the pool to exist yet - and a failure here leaves nothing half-created.
                If request.GrantApplicationPoolAccess Then
                    GrantContentAccess(fullPath, poolName)
                    log?.Invoke("Granted read access on " & fullPath & " to " &
                                ApplicationPoolIdentityPrefix & poolName & " and IIS_IUSRS.")
                End If

                If FindApplicationPool(manager, poolName) Is Nothing Then
                    Dim pool = manager.ApplicationPools.Add(poolName)
                    pool.ManagedRuntimeVersion = If(request.ManagedRuntimeVersion, "v4.0")
                    pool.ManagedPipelineMode = ManagedPipelineMode.Integrated
                    pool.ProcessModel.IdentityType = ProcessModelIdentityType.ApplicationPoolIdentity
                    pool.AutoStart = True
                    createdPool = True
                End If

                Dim site = manager.Sites.Add(request.SiteName, "http", request.BindingInformation, fullPath)
                site.ServerAutoStart = True

                Dim rootApp = IisFtp.FindRootApplication(site)
                If rootApp IsNot Nothing Then rootApp.ApplicationPoolName = poolName

                manager.CommitChanges()
            End Using

            If createdPool Then log?.Invoke("Created application pool " & poolName & " (" &
                                            If(String.IsNullOrEmpty(request.ManagedRuntimeVersion), "No Managed Code", request.ManagedRuntimeVersion) & ").")
            log?.Invoke("Created web site " & request.SiteName & " on " & request.BindingInformation & ".")
        End Sub

        ''' <summary>
        ''' An application pool's virtual account SID is derived from its name rather than
        ''' allocated, so it can be computed without the pool existing yet. Looking the name
        ''' "IIS AppPool\&lt;pool&gt;" up instead fails with "some or all identity references
        ''' could not be translated" until Windows has registered the mapping, which is a
        ''' race this side-steps entirely.
        '''
        ''' SID = S-1-5-82-{5 little-endian uint32s of SHA1(lowercased pool name as UTF-16LE)}.
        ''' </summary>
        Public Shared Function ApplicationPoolSid(poolName As String) As SecurityIdentifier
            Dim nameBytes = Encoding.Unicode.GetBytes(poolName.ToLowerInvariant())

            ' Named "hasher", not "sha1": VB is case-insensitive and would shadow the type.
            Using hasher = SHA1.Create()
                Dim hash = hasher.ComputeHash(nameBytes)
                Dim parts(4) As String
                For i = 0 To 4
                    parts(i) = BitConverter.ToUInt32(hash, i * 4).ToString(CultureInfo.InvariantCulture)
                Next
                Return New SecurityIdentifier("S-1-5-82-" & String.Join("-", parts))
            End Using
        End Function

        ''' <summary>
        ''' Read and execute for the pool identity, plus IIS_IUSRS, which is what static and
        ''' ASP.NET content needs. Write access is deliberately not granted - an upload
        ''' folder should be an explicit, narrower decision.
        ''' </summary>
        Public Shared Sub GrantContentAccess(physicalPath As String, poolName As String)
            Dim rights = FileSystemRights.ReadAndExecute Or FileSystemRights.Synchronize

            Try
                FolderAcl.GrantRights(physicalPath, ApplicationPoolSid(poolName), rights)
            Catch ex As Exception
                Throw New InvalidOperationException("Could not grant access to " & ApplicationPoolIdentityPrefix &
                                                    poolName & ": " & ex.Message, ex)
            End Try

            Try
                FolderAcl.GrantRights(physicalPath, "IIS_IUSRS", rights)
            Catch ex As Exception
                Throw New InvalidOperationException("Could not grant access to IIS_IUSRS: " & ex.Message, ex)
            End Try
        End Sub

        Public Shared Sub DeleteWebSite(siteName As String, deleteApplicationPool As Boolean, log As Action(Of String))
            Dim poolName As String = Nothing

            Using manager As New ServerManager()
                Dim site = IisFtp.FindSite(manager, siteName)
                If site Is Nothing Then Return

                Dim rootApp = IisFtp.FindRootApplication(site)
                If rootApp IsNot Nothing Then poolName = rootApp.ApplicationPoolName

                manager.Sites.Remove(site)

                If deleteApplicationPool AndAlso Not String.IsNullOrEmpty(poolName) Then
                    If IsPoolStillInUse(manager, poolName, siteName) Then
                        log?.Invoke("Kept application pool " & poolName & " - other sites still use it.")
                    Else
                        Dim pool = FindApplicationPool(manager, poolName)
                        If pool IsNot Nothing Then
                            manager.ApplicationPools.Remove(pool)
                            log?.Invoke("Removed application pool " & poolName & ".")
                        End If
                    End If
                End If

                manager.CommitChanges()
            End Using

            log?.Invoke("Deleted web site " & siteName & ".")
        End Sub

        Public Shared Sub SetSiteRunning(siteName As String, running As Boolean)
            Using manager As New ServerManager()
                Dim site = IisFtp.FindSite(manager, siteName)
                If site Is Nothing Then Throw New InvalidOperationException("Site '" & siteName & "' was not found.")
                If running Then site.Start() Else site.Stop()
            End Using
        End Sub

        Public Shared Sub RecycleApplicationPool(poolName As String)
            Using manager As New ServerManager()
                Dim pool = FindApplicationPool(manager, poolName)
                If pool Is Nothing Then Throw New InvalidOperationException("Application pool '" & poolName & "' was not found.")
                pool.Recycle()
            End Using
        End Sub

        Private Shared Function IsPoolStillInUse(manager As ServerManager, poolName As String, excludingSite As String) As Boolean
            For Each site As Site In manager.Sites
                If String.Equals(site.Name, excludingSite, StringComparison.OrdinalIgnoreCase) Then Continue For
                For Each app As Microsoft.Web.Administration.Application In site.Applications
                    If String.Equals(app.ApplicationPoolName, poolName, StringComparison.OrdinalIgnoreCase) Then Return True
                Next
            Next
            Return False
        End Function

        ''' <summary>
        ''' IIS refuses to start two sites on the same ip:port:host, and the second one fails
        ''' silently at start rather than at creation - better to catch it here.
        ''' </summary>
        Private Shared Sub AssertBindingIsFree(manager As ServerManager, bindingInformation As String)
            For Each site As Site In manager.Sites
                For Each binding As Binding In site.Bindings
                    If binding.Protocol <> "http" Then Continue For
                    If Not String.Equals(binding.BindingInformation, bindingInformation, StringComparison.OrdinalIgnoreCase) Then Continue For

                    ' A binding ending in ":" has no host header, so it answers for every
                    ' name on that port. Giving the new site a host name resolves it.
                    If bindingInformation.EndsWith(":", StringComparison.Ordinal) Then
                        Throw New InvalidOperationException(
                            "Site '" & site.Name & "' already listens on " & bindingInformation &
                            " with no host name, so it answers for every address on that port." & Environment.NewLine &
                            Environment.NewLine &
                            "Give this site a host name (for example www.example.com) so the two can share port " &
                            bindingInformation.Split(":"c)(1) & ", or pick a different port.")
                    End If

                    Throw New InvalidOperationException("Site '" & site.Name & "' already listens on " &
                                                        bindingInformation & ". Use a different port or host name.")
                Next
            Next
        End Sub

#End Region

    End Class

End Namespace
