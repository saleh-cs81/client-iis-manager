Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    ''' <summary>
    ''' Issues a Let's Encrypt certificate for one IIS site by driving win-acme. The command
    ''' line is composed from the fields but stays editable, so a win-acme version that
    ''' renames an argument can still be used without rebuilding this tool.
    ''' </summary>
    Public Class CertificateDialog
        Inherits Form

        Private ReadOnly _site As WebSiteInfo
        Private ReadOnly _log As Action(Of String)
        Private _runner As WinAcmeRunner
        Private _commandEditedByUser As Boolean
        Private _suppressCommandTracking As Boolean

        ' True when opened without an IIS site — always exports PFX, never installs to IIS.
        Private ReadOnly _standaloneMode As Boolean

        Private txtExePath As TextBox
        Private lblExeVersion As Label
        Private txtHosts As TextBox
        Private txtEmail As TextBox
        Private cboValidation As ComboBox
        Private chkStaging As CheckBox
        Private chkVerbose As CheckBox
        Private chkInteractive As CheckBox
        Private chkSaveAsPfx As CheckBox
        Private txtPfxFolder As TextBox
        Private txtPfxPassword As TextBox
        Private lblPfxFolder As Label
        Private lblPfxPassword As Label
        Private btnBrowsePfx As Button
        Private dtpRenewalExpiry As DateTimePicker
        Private txtCommand As TextBox
        Private txtOutput As TextBox
        Private btnRun As Button
        Private btnStop As Button
        Private btnClose As Button

        ''' <summary>True once win-acme has exited successfully, so the caller can refresh.</summary>
        Public Property CertificateIssued As Boolean

        Public Sub New(site As WebSiteInfo, log As Action(Of String))
            _site = site
            _standaloneMode = String.IsNullOrEmpty(site?.Name)
            _log = If(log, Sub(message As String)
                           End Sub)
            InitializeComponent()
            LoadDefaults()
        End Sub

        Private Const LabelX As Integer = 12
        Private Const FieldX As Integer = 148
        Private Const FieldW As Integer = 428
        Private Const BrowseW As Integer = 70

        Private Sub InitializeComponent()
            Dim tips As New ToolTip()

            ' ── wacs.exe ─────────────────────────────────────────────────────────
            Dim lblExe As New Label With {.Text = "wacs.exe:", .Location = New Point(LabelX, 20), .AutoSize = True}
            txtExePath = New TextBox With {.Location = New Point(FieldX, 17), .Width = FieldW - BrowseW - 6}
            Dim btnBrowseExe As New Button With {.Text = "Browse...", .Location = New Point(FieldX + FieldW - BrowseW, 16), .Size = New Size(BrowseW, 23)}
            lblExeVersion = New Label With {.Location = New Point(FieldX, 44), .AutoSize = True, .ForeColor = SystemColors.GrayText}
            tips.SetToolTip(txtExePath, "Path to wacs.exe (win-acme). Download from https://www.win-acme.com and unzip to C:\wac")

            ' ── Domain names ─────────────────────────────────────────────────────
            Dim lblHosts As New Label With {.Text = "Domain names:", .Location = New Point(LabelX, 72), .AutoSize = True}
            txtHosts = New TextBox With {.Location = New Point(FieldX, 69), .Width = FieldW}
            Dim lblHostsHint As New Label With {
                .Text = "One or more domain names (comma-separated) that point to this server's public IP — required for DNS verification.",
                .Location = New Point(FieldX, 95), .Width = FieldW, .Height = 32,
                .ForeColor = SystemColors.GrayText}

            ' ── Email ────────────────────────────────────────────────────────────
            Dim lblEmail As New Label With {.Text = "Contact e-mail:", .Location = New Point(LabelX, 134), .AutoSize = True}
            txtEmail = New TextBox With {.Location = New Point(FieldX, 131), .Width = 240}
            Dim lblEmailHint As New Label With {
                .Text = "Let's Encrypt sends expiry warnings to this address.",
                .Location = New Point(FieldX + 246, 134), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            ' ── Validation + options ─────────────────────────────────────────────
            Dim lblValidation As New Label With {.Text = "Validation:", .Location = New Point(LabelX, 164), .AutoSize = True}
            cboValidation = New ComboBox With {.Location = New Point(FieldX, 161), .Width = 130,
                                               .DropDownStyle = ComboBoxStyle.DropDownList}
            cboValidation.Items.AddRange(New Object() {"selfhosting", "filesystem"})
            ' selfhosting is the default in standalone mode (no web server required).
            ' filesystem requires --webroot and an existing web server on port 80.
            cboValidation.SelectedIndex = 0
            tips.SetToolTip(cboValidation,
                "selfhosting — win-acme opens port 80 itself to answer the Let's Encrypt challenge." & vbCrLf &
                "  Use this when there is no existing web server on port 80." & vbCrLf &
                "  Port 80 must be reachable from the internet." & vbCrLf & vbCrLf &
                "filesystem — win-acme writes a temporary file into the web root of a running site." & vbCrLf &
                "  Use this only when a web server is already serving the domain on port 80." & vbCrLf &
                "  Requires the web server's root folder path.")

            chkStaging = New CheckBox With {
                .Text = "Staging (test run — untrusted cert)",
                .Location = New Point(FieldX + 138, 163), .AutoSize = True, .Checked = True}
            tips.SetToolTip(chkStaging,
                "Uses the Let's Encrypt TEST server." & vbCrLf &
                "The certificate it issues is NOT trusted by browsers, but rate limits are generous." & vbCrLf &
                "Always do a staging run first, then uncheck this for the real certificate.")

            chkVerbose = New CheckBox With {.Text = "Verbose", .Location = New Point(FieldX + 388, 163), .AutoSize = True}
            tips.SetToolTip(chkVerbose, "Show detailed win-acme debug output — useful when troubleshooting.")

            chkInteractive = New CheckBox With {
                .Text = "Open console (answer prompts manually)",
                .Location = New Point(FieldX + 138, 185), .AutoSize = True}
            tips.SetToolTip(chkInteractive, "Runs win-acme in a visible console window — only needed if win-acme asks interactive questions.")

            ' ── PFX / output section ─────────────────────────────────────────────
            Dim pfxY As Integer
            Dim pfxSectionControl As Control   ' placeholder added to Controls.AddRange below
            If _standaloneMode Then
                pfxSectionControl = New Label With {
                    .Text = "Certificate output  (always saved as PFX — no IIS required)",
                    .Location = New Point(LabelX, 216), .AutoSize = True,
                    .Font = New Font(Font, FontStyle.Bold)}
                chkSaveAsPfx = New CheckBox With {.Checked = True, .Visible = False}
                pfxY = 238
            Else
                chkSaveAsPfx = New CheckBox With {
                    .Text = "Save as PFX file  (instead of binding the certificate directly in IIS)",
                    .Location = New Point(LabelX, 216), .AutoSize = True}
                tips.SetToolTip(chkSaveAsPfx,
                    "Checked: win-acme saves the certificate as a .pfx file — you then import it wherever needed." & vbCrLf &
                    "Unchecked: win-acme installs the certificate directly into the IIS HTTPS binding for this site.")
                pfxSectionControl = chkSaveAsPfx
                pfxY = 242
            End If

            lblPfxFolder = New Label With {.Text = "Save folder:", .Location = New Point(LabelX + 8, pfxY + 3), .AutoSize = True,
                                           .Enabled = _standaloneMode}
            txtPfxFolder = New TextBox With {.Location = New Point(FieldX, pfxY), .Width = FieldW - BrowseW - 6,
                                             .Enabled = _standaloneMode}
            btnBrowsePfx = New Button With {.Text = "Browse...", .Location = New Point(FieldX + FieldW - BrowseW, pfxY - 1),
                                            .Size = New Size(BrowseW, 23), .Enabled = _standaloneMode}
            tips.SetToolTip(txtPfxFolder, "Folder where the .pfx certificate file will be saved.")

            lblPfxPassword = New Label With {.Text = "PFX password:", .Location = New Point(LabelX + 8, pfxY + 30), .AutoSize = True,
                                             .Enabled = _standaloneMode}
            txtPfxPassword = New TextBox With {.Location = New Point(FieldX, pfxY + 27), .Width = 180,
                                               .PasswordChar = "*"c, .Enabled = _standaloneMode}
            Dim lblPfxPasswordHint As New Label With {
                .Text = "Optional — leave blank for no password.",
                .Location = New Point(FieldX + 186, pfxY + 30), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            ' ── Auto-renew expiry ────────────────────────────────────────────────
            Dim renewY = pfxY + 60
            Dim lblRenewalExpiry As New Label With {
                .Text = "Auto-renew until:", .Location = New Point(LabelX, renewY + 3), .AutoSize = True}
            dtpRenewalExpiry = New DateTimePicker With {
                .Location = New Point(FieldX, renewY), .Width = 140,
                .Format = DateTimePickerFormat.Short,
                .Value = DateTime.Now.AddYears(1)}
            tips.SetToolTip(dtpRenewalExpiry,
                "The Windows Scheduled Task created by win-acme for automatic renewal" & vbCrLf &
                "will stop running after this date. Default is 1 year from today.")
            Dim lblRenewalHint As New Label With {
                .Text = "The scheduled auto-renewal task will stop after this date.",
                .Location = New Point(FieldX + 146, renewY + 3), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            ' ── Command (advanced / editable) ────────────────────────────────────
            Dim cmdY = renewY + 32
            Dim lblCommand As New Label With {.Text = "Command:", .Location = New Point(LabelX, cmdY + 4), .AutoSize = True,
                                              .ForeColor = SystemColors.GrayText}
            txtCommand = New TextBox With {.Location = New Point(FieldX, cmdY), .Width = FieldW, .Height = 44,
                                           .Multiline = True, .ScrollBars = ScrollBars.Vertical,
                                           .Font = New Font("Consolas", 8.5!)}
            tips.SetToolTip(txtCommand, "Full command line passed to wacs.exe — auto-built from the fields above. You can edit it manually if needed.")

            ' ── Buttons ──────────────────────────────────────────────────────────
            Dim btnY = cmdY + 52
            btnRun = New Button With {.Text = "Run", .Location = New Point(FieldX, btnY), .Size = New Size(80, 27)}
            btnStop = New Button With {.Text = "Stop", .Location = New Point(FieldX + 86, btnY), .Size = New Size(80, 27), .Enabled = False}
            Dim btnReset As New Button With {.Text = "Reset command", .Location = New Point(FieldX + 172, btnY), .Size = New Size(110, 27)}
            tips.SetToolTip(btnReset, "Discard manual edits to the command and rebuild it from the fields above.")
            btnClose = New Button With {.Text = "Close", .Location = New Point(FieldX + FieldW - 80, btnY), .Size = New Size(80, 27),
                                        .DialogResult = DialogResult.Cancel}

            ' ── Output ───────────────────────────────────────────────────────────
            Dim outY = btnY + 35
            txtOutput = New TextBox With {
                .Location = New Point(LabelX, outY), .Size = New Size(FieldX + FieldW - LabelX, 170),
                .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both, .WordWrap = False,
                .BackColor = SystemColors.Window, .Font = New Font("Consolas", 8.5!),
                .Anchor = AnchorStyles.Top Or AnchorStyles.Left Or AnchorStyles.Right Or AnchorStyles.Bottom}

            ' ── Wire events ──────────────────────────────────────────────────────
            AddHandler btnBrowseExe.Click, AddressOf BrowseForExecutable
            AddHandler txtExePath.TextChanged, Sub() ShowExecutableVersion()
            AddHandler txtHosts.TextChanged, Sub() RebuildCommand()
            AddHandler txtEmail.TextChanged, Sub() RebuildCommand()
            AddHandler cboValidation.SelectedIndexChanged, Sub() RebuildCommand()
            AddHandler chkStaging.CheckedChanged, Sub() RebuildCommand()
            AddHandler chkVerbose.CheckedChanged, Sub() RebuildCommand()
            AddHandler txtCommand.TextChanged, Sub()
                                                   If Not _suppressCommandTracking Then _commandEditedByUser = True
                                               End Sub
            AddHandler btnReset.Click, Sub()
                                           _commandEditedByUser = False
                                           RebuildCommand()
                                       End Sub
            AddHandler btnRun.Click, AddressOf RunWinAcme
            AddHandler btnStop.Click, Sub() _runner?.Cancel()
            AddHandler chkSaveAsPfx.CheckedChanged, AddressOf OnSaveAsPfxChanged
            AddHandler txtPfxFolder.TextChanged, Sub() RebuildCommand()
            AddHandler txtPfxPassword.TextChanged, Sub() RebuildCommand()
            AddHandler btnBrowsePfx.Click, AddressOf BrowseForPfxFolder

            ' ── Form ─────────────────────────────────────────────────────────────
            CancelButton = btnClose
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(FieldX + FieldW + LabelX, outY + 170 + 12)
            MinimumSize = New Size(500, 520)
            Controls.AddRange(New Control() {lblExe, txtExePath, btnBrowseExe, lblExeVersion,
                                             lblHosts, txtHosts, lblHostsHint,
                                             lblEmail, txtEmail, lblEmailHint,
                                             lblValidation, cboValidation, chkStaging, chkVerbose, chkInteractive,
                                             pfxSectionControl,
                                             lblPfxFolder, txtPfxFolder, btnBrowsePfx,
                                             lblPfxPassword, txtPfxPassword, lblPfxPasswordHint,
                                             lblRenewalExpiry, dtpRenewalExpiry, lblRenewalHint,
                                             lblCommand, txtCommand,
                                             btnRun, btnStop, btnReset, btnClose,
                                             txtOutput})
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = If(_standaloneMode,
                      "Let's Encrypt SSL certificate — PFX export",
                      "Let's Encrypt SSL certificate — " & _site.Name)
        End Sub

        Private Sub LoadDefaults()
            txtExePath.Text = WinAcme.FindExecutable()
            If txtExePath.Text.Length = 0 Then
                txtExePath.Text = Path.Combine(WinAcme.DefaultInstallFolder, WinAcme.ExecutableName)
            End If

            txtHosts.Text = String.Join(", ", WinAcme.HostNamesFor(_site))
            txtEmail.Text = AppSettings.Read(AppSettings.ContactEmailKey, String.Empty)

            ShowExecutableVersion()
            RebuildCommand()

            If _standaloneMode Then
                AppendOutput("Standalone mode — no IIS site. Enter the domain name(s) above, choose a save folder, then click Run.")
            End If
        End Sub

        Private Sub OnSaveAsPfxChanged(sender As Object, e As EventArgs)
            Dim pfxMode = chkSaveAsPfx.Checked
            lblPfxFolder.Enabled = pfxMode
            txtPfxFolder.Enabled = pfxMode
            btnBrowsePfx.Enabled = pfxMode
            lblPfxPassword.Enabled = pfxMode
            txtPfxPassword.Enabled = pfxMode
            RebuildCommand()
        End Sub

        Private Sub BrowseForPfxFolder(sender As Object, e As EventArgs)
            Using dialog As New FolderBrowserDialog()
                dialog.Description = "Select the folder where the PFX certificate file will be saved"
                If Directory.Exists(txtPfxFolder.Text) Then dialog.SelectedPath = txtPfxFolder.Text
                If dialog.ShowDialog(Me) = DialogResult.OK Then txtPfxFolder.Text = dialog.SelectedPath
            End Using
        End Sub

        Private Sub BrowseForExecutable(sender As Object, e As EventArgs)
            Using dialog As New OpenFileDialog()
                dialog.Title = "Locate wacs.exe"
                dialog.Filter = "win-acme (wacs.exe)|wacs.exe|Programs (*.exe)|*.exe"
                dialog.FileName = WinAcme.ExecutableName

                Dim startFolder = Path.GetDirectoryName(txtExePath.Text)
                If Not String.IsNullOrEmpty(startFolder) AndAlso Directory.Exists(startFolder) Then
                    dialog.InitialDirectory = startFolder
                ElseIf Directory.Exists(WinAcme.DefaultInstallFolder) Then
                    dialog.InitialDirectory = WinAcme.DefaultInstallFolder
                End If

                If dialog.ShowDialog(Me) = DialogResult.OK Then txtExePath.Text = dialog.FileName
            End Using
        End Sub

        Private Sub ShowExecutableVersion()
            If File.Exists(txtExePath.Text) Then
                lblExeVersion.ForeColor = SystemColors.GrayText
                lblExeVersion.Text = "win-acme " & WinAcme.DescribeVersion(txtExePath.Text)
            Else
                lblExeVersion.ForeColor = Color.Firebrick
                lblExeVersion.Text = "Not found. Download win-acme and unzip it to " & WinAcme.DefaultInstallFolder & "."
            End If
        End Sub

        Private Sub RebuildCommand()
            If _commandEditedByUser Then Return

            Dim request As New CertificateRequest With {
                .SiteId = _site.Id,
                .SiteName = _site.Name,
                .HostNames = txtHosts.Text,
                .WebRoot = Environment.ExpandEnvironmentVariables(If(_site.PhysicalPath, String.Empty)),
                .EmailAddress = txtEmail.Text,
                .Validation = CStr(cboValidation.SelectedItem),
                .UseStagingServer = chkStaging.Checked,
                .Verbose = chkVerbose.Checked,
                .SaveAsPfx = chkSaveAsPfx.Checked,
                .PfxOutputFolder = txtPfxFolder.Text,
                .PfxPassword = txtPfxPassword.Text
            }

            _suppressCommandTracking = True
            txtCommand.Text = WinAcme.BuildArguments(request)
            _suppressCommandTracking = False
        End Sub

        Private Sub RunWinAcme(sender As Object, e As EventArgs)
            Dim exePath = txtExePath.Text.Trim()
            If Not File.Exists(exePath) Then
                MessageBox.Show(Me, "Could not find wacs.exe at:" & Environment.NewLine & exePath,
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            If txtHosts.Text.Trim().Length = 0 Then
                MessageBox.Show(Me, "Enter at least one host name.", Program.AppTitle,
                                MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            If chkSaveAsPfx.Checked AndAlso txtPfxFolder.Text.Trim().Length = 0 Then
                MessageBox.Show(Me, "Enter the output folder where the PFX file will be saved.",
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            WinAcme.RememberExecutable(exePath)
            If txtEmail.Text.Trim().Length > 0 Then AppSettings.Write(AppSettings.ContactEmailKey, txtEmail.Text.Trim())

            txtOutput.Clear()
            AppendOutput(exePath & " " & txtCommand.Text)
            AppendOutput(New String("-"c, 70))
            If chkInteractive.Checked Then
                AppendOutput("Running in a separate console window - the output appears there, not here.")
            End If
            _log("Running win-acme for " & _site.Name & (If(chkStaging.Checked, " (staging)", " (live)")) & ".")

            SetRunning(True)
            Try
                _runner = New WinAcmeRunner()
                AddHandler _runner.OutputReceived, AddressOf OnRunnerOutput
                AddHandler _runner.Exited, AddressOf OnRunnerExited
                _runner.Start(exePath, txtCommand.Text, chkInteractive.Checked)
            Catch ex As Exception
                SetRunning(False)
                AppendOutput("Failed to start win-acme: " & ex.Message)
                _log("Failed to start win-acme: " & ex.Message)
            End Try
        End Sub

        ' Both handlers arrive on a background thread, so everything is marshalled back.

        Private Sub OnRunnerOutput(line As String)
            If InvokeRequired Then
                BeginInvoke(New Action(Of String)(AddressOf OnRunnerOutput), line)
                Return
            End If
            AppendOutput(line)
        End Sub

        Private Sub OnRunnerExited(exitCode As Integer)
            If InvokeRequired Then
                BeginInvoke(New Action(Of Integer)(AddressOf OnRunnerExited), exitCode)
                Return
            End If

            SetRunning(False)
            AppendOutput(New String("-"c, 70))

            If exitCode = 0 Then
                CertificateIssued = True
                AppendOutput("win-acme finished successfully.")
                _log("win-acme issued a certificate for " & _site.Name & ".")

                ' Limit the renewal scheduled task to the user-chosen expiry date.
                Dim expiryDate = dtpRenewalExpiry.Value.Date
                Dim limitMsg = TaskSchedulerHelper.SetRenewalExpiry(chkStaging.Checked, expiryDate)
                If limitMsg Is Nothing Then
                    Dim expiryStr = expiryDate.ToString("yyyy-MM-dd")
                    AppendOutput($"Renewal task limited — the scheduled task will stop renewing after {expiryStr}.")
                    _log($"win-acme renewal task set to expire on {expiryStr}.")
                Else
                    AppendOutput("Note: " & limitMsg)
                End If

                If chkStaging.Checked Then
                    AppendOutput("")
                    AppendOutput("This was the STAGING server, so the certificate is not trusted by browsers.")
                    AppendOutput("Clear the staging checkbox and run again to get a real certificate.")
                End If
            Else
                AppendOutput("win-acme exited with code " & exitCode & ". See the output above for the reason.")
                _log("win-acme failed for " & _site.Name & " with exit code " & exitCode & ".")
            End If
        End Sub

        Private Sub SetRunning(running As Boolean)
            btnRun.Enabled = Not running
            btnStop.Enabled = running
            btnClose.Enabled = Not running
            Cursor = If(running, Cursors.AppStarting, Cursors.Default)
        End Sub

        Private Sub AppendOutput(line As String)
            txtOutput.AppendText(line & Environment.NewLine)
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            If _runner IsNot Nothing AndAlso _runner.IsRunning Then
                If MessageBox.Show(Me, "win-acme is still running. Stop it and close?", Program.AppTitle,
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then
                    e.Cancel = True
                    Return
                End If
                _runner.Cancel()
            End If

            _runner?.Dispose()
            MyBase.OnFormClosing(e)
        End Sub

    End Class

End Namespace
