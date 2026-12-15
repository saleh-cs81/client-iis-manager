Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text

Namespace Core

    Public NotInheritable Class CertificateRequest
        Public Property SiteId As Long
        Public Property SiteName As String
        Public Property HostNames As String
        Public Property WebRoot As String
        Public Property EmailAddress As String
        Public Property Validation As String
        Public Property UseStagingServer As Boolean
        Public Property Verbose As Boolean

        ''' <summary>Run wacs.exe in its own console window instead of capturing its output.</summary>
        Public Property Interactive As Boolean

        ''' <summary>
        ''' When True, save the certificate as a PFX file instead of installing an HTTPS
        ''' binding in IIS. The renewal scheduled task replays the same command, so the PFX
        ''' is refreshed automatically on each renewal cycle.
        ''' </summary>
        Public Property SaveAsPfx As Boolean

        ''' <summary>Folder where win-acme writes the PFX file (--pfxfilepath).</summary>
        Public Property PfxOutputFolder As String

        ''' <summary>Optional password to protect the PFX file (--pfxpassword).</summary>
        Public Property PfxPassword As String
    End Class

    ''' <summary>
    ''' Drives win-acme (wacs.exe) to issue a Let's Encrypt certificate for an IIS site and
    ''' bind it. win-acme does the work: HTTP-01 validation, the HTTPS binding, and the
    ''' scheduled task that renews the certificate every 60 days or so - this only builds a
    ''' non-interactive command line and streams the output back.
    ''' </summary>
    Public NotInheritable Class WinAcme

        ''' <summary>Subfolder name next to the app's own exe where wacs.exe is bundled.</summary>
        Public Const BundledSubfolder As String = "wacs"
        Public Const DefaultInstallFolder As String = "C:\wac"
        Public Const ExecutableName As String = "wacs.exe"

        ''' <summary>
        ''' Staging is selected with --baseuri rather than --test on purpose. --test switches
        ''' win-acme into test MODE, which adds interactive confirmations ("Try in default
        ''' browser? (y/n*)") even under --accepttos. Those prompts call Console.ReadKey,
        ''' which throws as soon as output is captured or there is no console - and win-acme
        ''' reports the failure as "Error preparing for challenge answer", which looks like a
        ''' validation problem but is not. --baseuri points at the same staging endpoint and
        ''' leaves the run unattended.
        ''' </summary>
        Public Const StagingBaseUri As String = "https://acme-staging-v02.api.letsencrypt.org/"

        Public Shared ReadOnly ValidationModes As String() = {"filesystem", "selfhosting"}

        Private Sub New()
        End Sub

#Region "Locating wacs.exe"

        ''' <summary>Remembered path, the bundled subfolder, the default install folder, or empty.</summary>
        Public Shared Function FindExecutable() As String
            Dim remembered = AppSettings.Read(AppSettings.WinAcmePathKey, Nothing)
            If Not String.IsNullOrEmpty(remembered) AndAlso File.Exists(remembered) Then Return remembered

            ' wacs\wacs.exe next to the running exe (bundled distribution)
            Dim bundled = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, BundledSubfolder, ExecutableName)
            If File.Exists(bundled) Then Return bundled

            Dim standard = Path.Combine(DefaultInstallFolder, ExecutableName)
            If File.Exists(standard) Then Return standard

            Return String.Empty
        End Function

        Public Shared Sub RememberExecutable(path As String)
            AppSettings.Write(AppSettings.WinAcmePathKey, path)
        End Sub

        Public Shared Function DescribeVersion(exePath As String) As String
            Try
                Dim info = FileVersionInfo.GetVersionInfo(exePath)
                Return If(String.IsNullOrEmpty(info.ProductVersion), info.FileVersion, info.ProductVersion)
            Catch
                Return "unknown version"
            End Try
        End Function

#End Region

#Region "Command line"

        ''' <summary>
        ''' Host names worth requesting a certificate for: the host headers on the site's
        ''' bindings. A binding with no host header cannot be validated, so it is skipped.
        ''' </summary>
        Public Shared Function HostNamesFor(site As WebSiteInfo) As List(Of String)
            Dim hosts As New List(Of String)()
            If site Is Nothing OrElse String.IsNullOrEmpty(site.Bindings) Then Return hosts

            For Each binding In site.Bindings.Split(","c)
                ' Each entry looks like "http *:80:www.contoso.com".
                Dim trimmed = binding.Trim()
                Dim space = trimmed.IndexOf(" "c)
                If space < 0 Then Continue For

                Dim parts = trimmed.Substring(space + 1).Split(":"c)
                If parts.Length < 3 Then Continue For

                Dim host = parts(2).Trim()
                If host.Length = 0 Then Continue For
                If Not hosts.Any(Function(h) String.Equals(h, host, StringComparison.OrdinalIgnoreCase)) Then hosts.Add(host)
            Next
            Return hosts
        End Function

        ''' <summary>
        ''' Builds a fully unattended command line. It is shown to the user before it runs
        ''' and can be edited, which is what keeps this workable across win-acme versions
        ''' that rename arguments.
        ''' </summary>
        Public Shared Function BuildArguments(request As CertificateRequest) As String
            Dim arguments As New StringBuilder()

            If request.SaveAsPfx OrElse String.IsNullOrEmpty(request.SiteName) Then
                ' PFX / standalone mode: use manual target so win-acme does not need IIS.
                arguments.Append("--target manual")
                If Not String.IsNullOrWhiteSpace(request.HostNames) Then
                    arguments.Append(" --host ").Append(Quote(NormaliseHosts(request.HostNames)))
                End If
            Else
                ' IIS mode: target the specific site by id.
                arguments.Append("--target iis")
                arguments.Append(" --siteid ").Append(request.SiteId.ToString(CultureInfo.InvariantCulture))
                If Not String.IsNullOrWhiteSpace(request.HostNames) Then
                    arguments.Append(" --host ").Append(Quote(NormaliseHosts(request.HostNames)))
                End If
            End If

            arguments.Append(" --validation ").Append(If(request.Validation, "filesystem"))
            If String.Equals(request.Validation, "filesystem", StringComparison.OrdinalIgnoreCase) AndAlso
               Not String.IsNullOrWhiteSpace(request.WebRoot) Then
                arguments.Append(" --webroot ").Append(Quote(request.WebRoot))
            End If

            If request.SaveAsPfx OrElse String.IsNullOrEmpty(request.SiteName) Then
                ' Store as PFX file — no IIS binding needed.
                arguments.Append(" --store pfxfile")
                If Not String.IsNullOrWhiteSpace(request.PfxOutputFolder) Then
                    arguments.Append(" --pfxfilepath ").Append(Quote(request.PfxOutputFolder.Trim()))
                End If
                If Not String.IsNullOrWhiteSpace(request.PfxPassword) Then
                    arguments.Append(" --pfxpassword ").Append(Quote(request.PfxPassword))
                End If
            Else
                ' Install directly into the IIS HTTPS binding.
                arguments.Append(" --installation iis")
            End If
            arguments.Append(" --accepttos")

            If Not String.IsNullOrWhiteSpace(request.EmailAddress) Then
                arguments.Append(" --emailaddress ").Append(Quote(request.EmailAddress.Trim()))
            End If

            If request.UseStagingServer Then arguments.Append(" --baseuri ").Append(StagingBaseUri)
            If request.Verbose Then arguments.Append(" --verbose")

            Return arguments.ToString()
        End Function

        Private Shared Function NormaliseHosts(hostNames As String) As String
            Dim hosts = hostNames.Split(","c, ";"c, " "c).
                Select(Function(h) h.Trim()).
                Where(Function(h) h.Length > 0)
            Return String.Join(",", hosts)
        End Function

        ''' <summary>Quotes only when needed, so the previewed command stays readable.</summary>
        Private Shared Function Quote(value As String) As String
            If value.IndexOfAny(New Char() {" "c, """"c}) < 0 Then Return value
            Return """" & value.Replace("""", "\""") & """"
        End Function

#End Region

    End Class

    ''' <summary>
    ''' Runs wacs.exe and streams its console output line by line. Standard input is
    ''' redirected and closed immediately: if a win-acme version ever asks a question the
    ''' command line did not answer, it reads end-of-file and exits instead of hanging
    ''' forever behind a redirected console.
    ''' </summary>
    Public NotInheritable Class WinAcmeRunner
        Implements IDisposable

        Private _process As Process
        Private _disposed As Boolean

        Public Event OutputReceived(line As String)
        Public Event Exited(exitCode As Integer)

        Public ReadOnly Property IsRunning As Boolean
            Get
                Return _process IsNot Nothing AndAlso Not _process.HasExited
            End Get
        End Property

        ''' <summary>
        ''' With <paramref name="interactive"/> set, wacs.exe gets a real console window of
        ''' its own and nothing is captured - the escape hatch for any prompt the command
        ''' line did not answer, because a captured console cannot service Console.ReadKey.
        ''' </summary>
        Public Sub Start(exePath As String, arguments As String, Optional interactive As Boolean = False)
            If IsRunning Then Throw New InvalidOperationException("win-acme is already running.")
            If Not File.Exists(exePath) Then Throw New FileNotFoundException("Could not find " & exePath & ".")

            Dim info As New ProcessStartInfo(exePath, arguments) With {
                .UseShellExecute = False,
                .WorkingDirectory = Path.GetDirectoryName(exePath)
            }

            If interactive Then
                info.CreateNoWindow = False
            Else
                info.CreateNoWindow = True
                info.RedirectStandardOutput = True
                info.RedirectStandardError = True
                info.RedirectStandardInput = True
                info.StandardOutputEncoding = Encoding.UTF8
                info.StandardErrorEncoding = Encoding.UTF8
            End If

            _process = New Process() With {.StartInfo = info, .EnableRaisingEvents = True}
            AddHandler _process.Exited, Sub() RaiseEvent Exited(SafeExitCode())

            If Not interactive Then
                AddHandler _process.OutputDataReceived, AddressOf OnData
                AddHandler _process.ErrorDataReceived, AddressOf OnData
            End If

            _process.Start()

            If interactive Then Return

            _process.BeginOutputReadLine()
            _process.BeginErrorReadLine()

            ' Closed rather than left open: a prompt then reads end-of-file and win-acme
            ' fails fast instead of blocking forever on a console nobody can type into.
            Try
                _process.StandardInput.Close()
            Catch
                ' Nothing to close if the process exited immediately.
            End Try
        End Sub

        Public Sub Cancel()
            If Not IsRunning Then Return
            Try
                _process.Kill()
            Catch
                ' Already gone.
            End Try
        End Sub

        Private Sub OnData(sender As Object, e As DataReceivedEventArgs)
            If e.Data Is Nothing Then Return
            RaiseEvent OutputReceived(e.Data)
        End Sub

        Private Function SafeExitCode() As Integer
            Try
                Return _process.ExitCode
            Catch
                Return -1
            End Try
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            If _disposed Then Return
            _disposed = True
            Try
                If _process IsNot Nothing Then _process.Dispose()
            Catch
            End Try
        End Sub

    End Class

End Namespace
