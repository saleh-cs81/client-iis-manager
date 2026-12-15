Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    ''' <summary>
    ''' Site-level settings that have to be right before any account works: user isolation,
    ''' authentication, FTPS policy and the passive data port range.
    ''' </summary>
    Public Class SiteSetupDialog
        Inherits Form

        Private ReadOnly _log As Action(Of String)
        Private _loading As Boolean
        Private _originalPorts As PassivePortRange
        Private _originalHardened As Boolean

        Private cboSite As ComboBox
        Private btnNewSite As Button
        Private lblSiteDetail As Label
        Private cboIsolation As ComboBox
        Private chkBasic As CheckBox
        Private chkAnonymous As CheckBox
        Private cboControlPolicy As ComboBox
        Private cboDataPolicy As ComboBox
        Private numLowPort As NumericUpDown
        Private numHighPort As NumericUpDown
        Private txtExternalIp As TextBox
        Private chkHarden As CheckBox
        Private btnApply As Button
        Private btnRestart As Button

        Public ReadOnly Property SelectedSiteName As String
            Get
                Dim site = TryCast(cboSite.SelectedItem, FtpSiteInfo)
                Return If(site Is Nothing, Nothing, site.Name)
            End Get
        End Property

        Public Sub New(siteName As String, log As Action(Of String))
            _log = If(log, Sub(message As String)
                           End Sub)
            InitializeComponent()
            LoadSites(siteName)
        End Sub

        Private Sub InitializeComponent()
            Dim lblSite As New Label With {.Text = "FTP site:", .Location = New Point(16, 19), .AutoSize = True}
            cboSite = New ComboBox With {.Location = New Point(110, 16), .Width = 260,
                                         .DropDownStyle = ComboBoxStyle.DropDownList}
            btnNewSite = New Button With {.Text = "New site...", .Location = New Point(380, 15), .Size = New Size(92, 23)}
            lblSiteDetail = New Label With {.Location = New Point(110, 44), .Size = New Size(362, 32),
                                            .ForeColor = SystemColors.GrayText}

            Dim grpAuth As New GroupBox With {.Text = "Authentication and isolation", .Location = New Point(16, 84),
                                              .Size = New Size(456, 118)}
            Dim lblIsolation As New Label With {.Text = "User isolation:", .Location = New Point(12, 27), .AutoSize = True}
            cboIsolation = New ComboBox With {.Location = New Point(110, 24), .Width = 240,
                                              .DropDownStyle = ComboBoxStyle.DropDownList}
            cboIsolation.Items.AddRange(New Object() {"None", "StartInUsersDirectory", "IsolateRootDirectoryOnly",
                                                      "IsolateAllDirectories", "ActiveDirectory", "Custom"})
            Dim lblIsolationHint As New Label With {
                .Text = "Use IsolateAllDirectories - each user is confined to the virtual directory named after them.",
                .Location = New Point(12, 52), .Size = New Size(432, 16), .ForeColor = SystemColors.GrayText}
            chkBasic = New CheckBox With {.Text = "Basic authentication (required)", .Location = New Point(14, 74), .AutoSize = True}
            chkAnonymous = New CheckBox With {.Text = "Anonymous authentication", .Location = New Point(240, 74), .AutoSize = True}
            grpAuth.Controls.AddRange(New Control() {lblIsolation, cboIsolation, lblIsolationHint, chkBasic, chkAnonymous})

            Dim grpSsl As New GroupBox With {.Text = "FTPS", .Location = New Point(16, 210), .Size = New Size(456, 100)}
            Dim lblControl As New Label With {.Text = "Control channel:", .Location = New Point(12, 27), .AutoSize = True}
            cboControlPolicy = New ComboBox With {.Location = New Point(110, 24), .Width = 240,
                                                  .DropDownStyle = ComboBoxStyle.DropDownList}
            cboControlPolicy.Items.AddRange(New Object() {"SslAllow", "SslRequire", "SslRequireCredentialsOnly"})
            Dim lblData As New Label With {.Text = "Data channel:", .Location = New Point(12, 55), .AutoSize = True}
            cboDataPolicy = New ComboBox With {.Location = New Point(110, 52), .Width = 240,
                                               .DropDownStyle = ComboBoxStyle.DropDownList}
            cboDataPolicy.Items.AddRange(New Object() {"SslAllow", "SslRequire"})
            Dim lblSslHint As New Label With {
                .Text = "Requiring SSL needs a certificate bound to the site in IIS Manager > FTP SSL Settings.",
                .Location = New Point(12, 78), .Size = New Size(432, 16), .ForeColor = SystemColors.GrayText}
            grpSsl.Controls.AddRange(New Control() {lblControl, cboControlPolicy, lblData, cboDataPolicy, lblSslHint})

            Dim grpFirewall As New GroupBox With {.Text = "Passive data channel", .Location = New Point(16, 318),
                                                  .Size = New Size(456, 108)}
            Dim lblPorts As New Label With {.Text = "Port range:", .Location = New Point(12, 27), .AutoSize = True}
            numLowPort = New NumericUpDown With {.Location = New Point(110, 24), .Width = 80, .Minimum = 0, .Maximum = 65535}
            Dim lblTo As New Label With {.Text = "to", .Location = New Point(198, 27), .AutoSize = True}
            numHighPort = New NumericUpDown With {.Location = New Point(222, 24), .Width = 80, .Minimum = 0, .Maximum = 65535}
            Dim lblExternal As New Label With {.Text = "External IP:", .Location = New Point(12, 55), .AutoSize = True}
            txtExternalIp = New TextBox With {.Location = New Point(110, 52), .Width = 192}
            Dim lblFirewallHint As New Label With {
                .Text = "Server-wide setting; 0/0 lets Windows choose. Open port 21 and this range in the firewall." & Environment.NewLine &
                        "Behind NAT, set External IP to the public address. Changing the range restarts FTPSVC.",
                .Location = New Point(12, 76), .Size = New Size(432, 28), .ForeColor = SystemColors.GrayText}
            grpFirewall.Controls.AddRange(New Control() {lblPorts, numLowPort, lblTo, numHighPort,
                                                        lblExternal, txtExternalIp, lblFirewallHint})

            chkHarden = New CheckBox With {
                .Text = "Block console and Remote Desktop sign-in for the " & AccountService.FtpUsersGroup & " group",
                .Location = New Point(18, 434), .AutoSize = True}

            btnApply = New Button With {.Text = "Apply", .Location = New Point(196, 464), .Size = New Size(88, 27)}
            btnRestart = New Button With {.Text = "Restart FTPSVC", .Location = New Point(16, 464), .Size = New Size(110, 27)}
            Dim btnClose As New Button With {.Text = "Close", .Location = New Point(292, 464), .Size = New Size(88, 27),
                                             .DialogResult = DialogResult.Cancel}

            AddHandler cboSite.SelectedIndexChanged, AddressOf SiteChanged
            AddHandler btnNewSite.Click, AddressOf CreateSite
            AddHandler btnApply.Click, AddressOf ApplyChanges
            AddHandler btnRestart.Click, AddressOf RestartService

            CancelButton = btnClose
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(490, 504)
            Controls.AddRange(New Control() {lblSite, cboSite, btnNewSite, lblSiteDetail, grpAuth, grpSsl, grpFirewall,
                                             chkHarden, btnRestart, btnApply, btnClose})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = "FTP site setup"
        End Sub

        Private Sub LoadSites(preferred As String)
            _loading = True
            Try
                cboSite.Items.Clear()
                Dim sites = IisFtp.ListFtpSites()
                ' Named ftpSite, not site: Control.Site would shadow a loop variable called "site".
                For Each ftpSite In sites
                    cboSite.Items.Add(ftpSite)
                Next

                If sites.Count > 0 Then
                    Dim index = sites.FindIndex(Function(s) String.Equals(s.Name, preferred, StringComparison.OrdinalIgnoreCase))
                    cboSite.SelectedIndex = Math.Max(index, 0)
                End If
            Finally
                _loading = False
            End Try

            LoadCurrentSite()
        End Sub

        Private Sub SiteChanged(sender As Object, e As EventArgs)
            If _loading Then Return
            LoadCurrentSite()
        End Sub

        Private Sub LoadCurrentSite()
            Dim site = TryCast(cboSite.SelectedItem, FtpSiteInfo)
            Dim hasSite = site IsNot Nothing

            btnApply.Enabled = hasSite
            cboIsolation.Enabled = hasSite
            chkBasic.Enabled = hasSite
            chkAnonymous.Enabled = hasSite
            cboControlPolicy.Enabled = hasSite
            cboDataPolicy.Enabled = hasSite
            txtExternalIp.Enabled = hasSite

            If Not hasSite Then
                lblSiteDetail.Text = "No FTP site exists yet. Create one to get started."
                Return
            End If

            lblSiteDetail.Text = "Root: " & site.RootPhysicalPath & Environment.NewLine &
                                 "Binding: " & site.Bindings & "   State: " & site.State

            SelectOrAdd(cboIsolation, If(String.IsNullOrEmpty(site.IsolationMode), IisFtp.IsolateAllDirectories, site.IsolationMode))
            chkBasic.Checked = site.BasicAuthentication
            chkAnonymous.Checked = site.AnonymousAuthentication
            SelectOrAdd(cboControlPolicy, If(String.IsNullOrEmpty(site.ControlChannelPolicy), "SslAllow", site.ControlChannelPolicy))
            SelectOrAdd(cboDataPolicy, If(String.IsNullOrEmpty(site.DataChannelPolicy), "SslAllow", site.DataChannelPolicy))
            txtExternalIp.Text = site.ExternalIp4Address

            _originalPorts = IisFtp.GetPassivePortRange()
            numLowPort.Value = _originalPorts.Low
            numHighPort.Value = _originalPorts.High

            _originalHardened = IsGroupHardened()
            chkHarden.Checked = _originalHardened
        End Sub

        Private Shared Sub SelectOrAdd(combo As ComboBox, value As String)
            Dim index = combo.Items.IndexOf(value)
            If index < 0 Then index = combo.Items.Add(value)
            combo.SelectedIndex = index
        End Sub

        Private Shared Function IsGroupHardened() As Boolean
            Try
                Return AccountRights.HasRight(AccountService.FtpUsersGroup, AccountRights.DenyInteractive)
            Catch
                ' The group does not exist yet, so nothing is hardened.
                Return False
            End Try
        End Function

        Private Sub CreateSite(sender As Object, e As EventArgs)
            Using dialog As New NewSiteDialog()
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                Try
                    IisFtp.CreateFtpSite(dialog.SiteName, dialog.RootPath, dialog.BindingInformation)
                    _log("Created FTP site " & dialog.SiteName & " on " & dialog.BindingInformation & ".")

                    ' A brand new site defaults to no isolation and no basic auth, which is
                    ' useless for per-user folders - set it up straight away.
                    IisFtp.ApplySiteSettings(dialog.SiteName, IisFtp.IsolateAllDirectories,
                                             basicAuthentication:=True, anonymousAuthentication:=False,
                                             controlChannelPolicy:="SslAllow", dataChannelPolicy:="SslAllow",
                                             externalIp4Address:=String.Empty, log:=_log)
                    _log("Applied per-user isolation and basic authentication to " & dialog.SiteName & ".")
                Catch ex As Exception
                    MessageBox.Show(Me, "Could not create the site." & Environment.NewLine & Environment.NewLine & ex.Message,
                                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
                    Return
                End Try
                LoadSites(dialog.SiteName)
            End Using
        End Sub

        Private Sub ApplyChanges(sender As Object, e As EventArgs)
            Dim siteName = SelectedSiteName
            If siteName Is Nothing Then Return

            Cursor = Cursors.WaitCursor
            Try
                IisFtp.ApplySiteSettings(siteName,
                                         CStr(cboIsolation.SelectedItem),
                                         chkBasic.Checked,
                                         chkAnonymous.Checked,
                                         CStr(cboControlPolicy.SelectedItem),
                                         CStr(cboDataPolicy.SelectedItem),
                                         txtExternalIp.Text.Trim(),
                                         _log)
                _log("Applied site settings to " & siteName & ".")

                Dim low = CInt(numLowPort.Value)
                Dim high = CInt(numHighPort.Value)
                Dim portsChanged = (low <> _originalPorts.Low OrElse high <> _originalPorts.High)
                If portsChanged Then
                    IisFtp.SetPassivePortRange(low, high)
                    _log("Set the passive data port range to " & low & "-" & high & ".")
                End If

                If chkHarden.Checked <> _originalHardened Then
                    LocalUsers.EnsureGroup(AccountService.FtpUsersGroup, "FTP-only accounts created by FTP Account Manager.")
                    If chkHarden.Checked Then
                        AccountRights.Grant(AccountService.FtpUsersGroup,
                                            AccountRights.DenyInteractive, AccountRights.DenyRemoteInteractive)
                        _log("Denied console and RDP logon for the " & AccountService.FtpUsersGroup & " group.")
                    Else
                        AccountRights.Revoke(AccountService.FtpUsersGroup,
                                             AccountRights.DenyInteractive, AccountRights.DenyRemoteInteractive)
                        _log("Removed the logon restrictions from the " & AccountService.FtpUsersGroup & " group.")
                    End If
                    _originalHardened = chkHarden.Checked
                End If

                Cursor = Cursors.Default

                If portsChanged Then
                    _originalPorts = New PassivePortRange With {.Low = low, .High = high}
                    If MessageBox.Show(Me, "The passive port range only takes effect after the FTP service restarts." &
                                       Environment.NewLine & Environment.NewLine & "Restart FTPSVC now?",
                                       Program.AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
                        RestartService(sender, e)
                    End If
                Else
                    MessageBox.Show(Me, "Settings applied.", Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information)
                End If
            Catch ex As Exception
                Cursor = Cursors.Default
                MessageBox.Show(Me, "Could not apply the settings." & Environment.NewLine & Environment.NewLine & ex.Message,
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
            Finally
                Cursor = Cursors.Default
            End Try

            LoadCurrentSite()
        End Sub

        Private Sub RestartService(sender As Object, e As EventArgs)
            Cursor = Cursors.WaitCursor
            Try
                IisFtp.RestartFtpService()
                _log("Restarted the FTP service.")
            Catch ex As Exception
                MessageBox.Show(Me, "Could not restart FTPSVC." & Environment.NewLine & Environment.NewLine & ex.Message,
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
            Finally
                Cursor = Cursors.Default
            End Try
        End Sub

    End Class

End Namespace
