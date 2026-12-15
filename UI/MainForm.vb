Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    Partial Public Class MainForm

        Private _accounts As New List(Of FtpAccountView)()
        Private _loadingSites As Boolean
        Private _webSites As WebSitesView
        Private _databases As DatabasesView

        Public Sub New()
            InitializeComponent()
        End Sub

        Private ReadOnly Property SelectedSiteName As String
            Get
                Dim site = TryCast(cboSites.SelectedItem, FtpSiteInfo)
                Return If(site Is Nothing, Nothing, site.Name)
            End Get
        End Property

        Private Function CurrentService() As AccountService
            Dim name = SelectedSiteName
            If name Is Nothing Then Return Nothing
            Return New AccountService(name, AddressOf Log)
        End Function

        Private ReadOnly Property SelectedAccount As FtpAccountView
            Get
                If dgvAccounts.CurrentRow Is Nothing Then Return Nothing
                Return TryCast(dgvAccounts.CurrentRow.DataBoundItem, FtpAccountView)
            End Get
        End Property

#Region "Loading"

        Protected Overrides Sub OnLoad(e As EventArgs)
            MyBase.OnLoad(e)

            Dim assembly = Reflection.Assembly.GetExecutingAssembly()
            Dim version = assembly.GetName().Version.ToString(3)
            Text = Program.AppTitle & " " & version

            Log(Program.AppTitle & " " & version & ", built " &
                IO.File.GetLastWriteTime(assembly.Location).ToString("yyyy-MM-dd HH:mm") & ".")
            Try
                Log(IisFtp.DescribeManagementAssembly())
                Log("FTP service (FTPSVC) is " & IisFtp.FtpServiceStatus() & ".")
            Catch ex As Exception
                Log("IIS not available on this machine — FTP and Web site tabs will be empty.")
            End Try

            ' The views are cheap to construct; only the tab actually being looked at pays
            ' for its data. Startup used to query IIS twice and SQL Server three times
            ' before the window appeared.
            _webSites = New WebSitesView(AddressOf Log) With {.Dock = DockStyle.Fill}
            tabWeb.Controls.Add(_webSites)

            _databases = New DatabasesView(AddressOf Log) With {.Dock = DockStyle.Fill}
            tabDatabases.Controls.Add(_databases)

            LoadSites()
        End Sub

        ''' <summary>
        ''' Loads a tab the first time it is opened. It is not reloaded on every visit -
        ''' each view refreshes itself after its own operations and has a Refresh button,
        ''' so re-reading IIS and SQL Server on every tab click only costs time.
        ''' </summary>
        Private Sub tabs_SelectedIndexChanged(sender As Object, e As EventArgs) Handles tabs.SelectedIndexChanged
            If tabs.SelectedTab Is tabWeb Then
                _webSites?.EnsureLoaded()
            ElseIf tabs.SelectedTab Is tabDatabases Then
                _databases?.EnsureLoaded()
            End If
        End Sub

        Private Sub LoadSites(Optional preferredSite As String = Nothing)
            _loadingSites = True
            Try
                Dim previous = If(preferredSite, SelectedSiteName)
                Dim sites = IisFtp.ListFtpSites()

                cboSites.Items.Clear()
                ' Named ftpSite, not site: Control.Site would shadow a loop variable called "site".
                For Each ftpSite In sites
                    cboSites.Items.Add(ftpSite)
                Next

                If sites.Count = 0 Then
                    lblStatus.Text = "No FTP site found. Use 'Site setup...' to create one."
                Else
                    Dim index = sites.FindIndex(Function(s) String.Equals(s.Name, previous, StringComparison.OrdinalIgnoreCase))
                    cboSites.SelectedIndex = Math.Max(index, 0)
                End If
            Catch ex As Exception
                Log("IIS configuration not available: " & ex.Message)
                lblStatus.Text = "IIS not available — FTP tab is inactive."
            Finally
                _loadingSites = False
            End Try

            RefreshAccounts()
        End Sub

        Private Sub RefreshAccounts()
            Dim service = CurrentService()
            Dim hasSite = service IsNot Nothing

            tsbAdd.Enabled = hasSite
            If Not hasSite Then
                _accounts = New List(Of FtpAccountView)()
                dgvAccounts.DataSource = Nothing
                lblWarnings.Visible = False
                UpdateButtons()
                Return
            End If

            Dim keepSelected = If(SelectedAccount Is Nothing, Nothing, SelectedAccount.UserName)

            Cursor = Cursors.WaitCursor
            Try
                Dim overview = service.LoadOverview()
                _accounts = overview.Accounts
                dgvAccounts.DataSource = New BindingSource() With {.DataSource = _accounts}

                For Each row As DataGridViewRow In dgvAccounts.Rows
                    Dim view = TryCast(row.DataBoundItem, FtpAccountView)
                    If view Is Nothing Then Continue For
                    If Not view.IsHealthy Then row.DefaultCellStyle.ForeColor = Drawing.Color.Firebrick
                    If String.Equals(view.UserName, keepSelected, StringComparison.OrdinalIgnoreCase) Then
                        row.Selected = True
                        dgvAccounts.CurrentCell = row.Cells(0)
                    End If
                Next

                ShowWarnings(overview.Warnings)
                lblStatus.Text = _accounts.Count & " account(s) on " & service.SiteName & "."
            Catch ex As Exception
                ShowError("Could not list the accounts for this site.", ex)
            Finally
                Cursor = Cursors.Default
                UpdateButtons()
            End Try
        End Sub

        Private Sub ShowWarnings(warnings As List(Of String))
            If warnings Is Nothing OrElse warnings.Count = 0 Then
                lblWarnings.Visible = False
                Return
            End If
            lblWarnings.Text = "Site warnings:" & Environment.NewLine &
                               String.Join(Environment.NewLine, warnings.Select(Function(w) "  - " & w))
            lblWarnings.Height = 22 + warnings.Count * 15
            lblWarnings.Visible = True
        End Sub

        Private Sub UpdateButtons()
            Dim account = SelectedAccount
            Dim hasAccount = account IsNot Nothing

            tsbDelete.Enabled = hasAccount
            tsbPassword.Enabled = hasAccount AndAlso account.WindowsAccount <> "missing"
            tsbPermission.Enabled = hasAccount
            tsbToggleEnabled.Enabled = hasAccount AndAlso account.WindowsAccount <> "missing"
            tsbOpenFolder.Enabled = hasAccount AndAlso Not String.IsNullOrEmpty(account.PhysicalPath)
            tsbToggleEnabled.Text = If(hasAccount AndAlso account.WindowsAccount = "disabled", "Enable", "Disable")
        End Sub

#End Region

#Region "Commands"

        Private Sub cboSites_SelectedIndexChanged(sender As Object, e As EventArgs) Handles cboSites.SelectedIndexChanged
            If _loadingSites Then Return
            RefreshAccounts()
        End Sub

        Private Sub btnRefresh_Click(sender As Object, e As EventArgs) Handles btnRefresh.Click
            LoadSites()
        End Sub

        Private Sub dgvAccounts_SelectionChanged(sender As Object, e As EventArgs) Handles dgvAccounts.SelectionChanged
            UpdateButtons()
        End Sub

        Private Sub btnSiteSetup_Click(sender As Object, e As EventArgs) Handles btnSiteSetup.Click
            Try
                Using dialog As New SiteSetupDialog(SelectedSiteName, AddressOf Log)
                    dialog.ShowDialog(Me)
                    LoadSites(dialog.SelectedSiteName)
                End Using
            Catch ex As Exception
                ShowError("Could not open the site setup dialog.", ex)
            End Try
        End Sub

        Private Sub tsbAdd_Click(sender As Object, e As EventArgs) Handles tsbAdd.Click
            Dim service = CurrentService()
            If service Is Nothing Then Return

            ' Suggest a folder under <site root>\LocalUser, which is where FTP isolation
            ' expects to find per-user directories.
            Dim site = IisFtp.GetSite(service.SiteName)
            Dim suggestedParent = String.Empty
            If site IsNot Nothing AndAlso Not String.IsNullOrEmpty(site.RootPhysicalPath) Then
                suggestedParent = Path.Combine(Environment.ExpandEnvironmentVariables(site.RootPhysicalPath),
                                               IisFtp.IsolationContainer)
            End If

            Using dialog As New AccountDialog(suggestedParent)
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                If Not ConfirmFolderChoice(dialog.Request.PhysicalPath) Then Return

                Cursor = Cursors.WaitCursor
                Try
                    service.CreateAccount(dialog.Request)
                Catch ex As Exception
                    Cursor = Cursors.Default
                    ShowError("Could not create the account.", ex)
                    RefreshAccounts()
                    Return
                Finally
                    Cursor = Cursors.Default
                End Try

                RefreshAccounts()
                OfferConnectionDetails(dialog.Request)
            End Using
        End Sub

        Private Sub tsbDelete_Click(sender As Object, e As EventArgs) Handles tsbDelete.Click
            Dim service = CurrentService()
            Dim account = SelectedAccount
            If service Is Nothing OrElse account Is Nothing Then Return

            Dim consequences As New List(Of String) From {
                "Windows account      " & account.UserName,
                "Virtual directory    " & If(String.IsNullOrEmpty(account.RelativePath), "(none)", "/" & account.RelativePath),
                "Authorization rule   for this account only",
                "",
                "Folder               " & If(String.IsNullOrEmpty(account.PhysicalPath), "(none)", account.PhysicalPath)
            }

            ' The folder option is offered only when deleting it is actually permitted;
            ' otherwise the dialog shows why it is refused and leaves it switched off.
            Dim optionText As String = Nothing
            Dim blockedReason As String = Nothing
            If Not String.IsNullOrEmpty(account.PhysicalPath) AndAlso Directory.Exists(account.PhysicalPath) Then
                optionText = "Also move that folder and everything in it to the Recycle Bin"
                blockedReason = SafetyGuard.BlockedReason(account.PhysicalPath, service.SiteName,
                                                          "/" & If(account.RelativePath, account.UserName))
                consequences.Add("")
                consequences.Add("The folder is kept unless you tick the box below.")
            End If

            Dim deleteFolder As Boolean
            Using dialog As New DangerousActionDialog("Delete FTP account",
                                                      "Delete the FTP account '" & account.UserName & "'. This cannot be undone.",
                                                      consequences.ToArray(),
                                                      account.UserName,
                                                      optionText,
                                                      blockedReason)
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                deleteFolder = dialog.OptionChecked
            End Using

            Cursor = Cursors.WaitCursor
            Try
                service.DeleteAccount(account.UserName, deleteFolder)
            Catch ex As Exception
                ShowError("Could not fully delete the account.", ex)
            Finally
                Cursor = Cursors.Default
            End Try
            RefreshAccounts()
        End Sub

        Private Sub tsbPassword_Click(sender As Object, e As EventArgs) Handles tsbPassword.Click
            Dim service = CurrentService()
            Dim account = SelectedAccount
            If service Is Nothing OrElse account Is Nothing Then Return

            Using dialog As New PasswordDialog(account.UserName)
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                Try
                    service.ResetPassword(account.UserName, dialog.Password)
                    MessageBox.Show(Me, "New password for " & account.UserName & ":" & Environment.NewLine &
                                    Environment.NewLine & dialog.Password,
                                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information)
                Catch ex As Exception
                    ShowError("Could not reset the password.", ex)
                End Try
            End Using
        End Sub

        Private Sub tsmiReadOnly_Click(sender As Object, e As EventArgs) Handles tsmiReadOnly.Click
            ApplyPermission(FtpPermission.ReadOnlyAccess)
        End Sub

        Private Sub tsmiReadWrite_Click(sender As Object, e As EventArgs) Handles tsmiReadWrite.Click
            ApplyPermission(FtpPermission.ReadWriteAccess)
        End Sub

        Private Sub ApplyPermission(permission As FtpPermission)
            Dim service = CurrentService()
            Dim account = SelectedAccount
            If service Is Nothing OrElse account Is Nothing Then Return

            Try
                service.SetPermission(account.UserName, account.PhysicalPath, permission)
            Catch ex As Exception
                ShowError("Could not change the access level.", ex)
            End Try
            RefreshAccounts()
        End Sub

        Private Sub tsbToggleEnabled_Click(sender As Object, e As EventArgs) Handles tsbToggleEnabled.Click
            Dim service = CurrentService()
            Dim account = SelectedAccount
            If service Is Nothing OrElse account Is Nothing Then Return

            Try
                service.SetEnabled(account.UserName, account.WindowsAccount = "disabled")
            Catch ex As Exception
                ShowError("Could not change the account state.", ex)
            End Try
            RefreshAccounts()
        End Sub

        Private Sub tsbOpenFolder_Click(sender As Object, e As EventArgs) Handles tsbOpenFolder.Click
            Dim account = SelectedAccount
            If account Is Nothing OrElse String.IsNullOrEmpty(account.PhysicalPath) Then Return
            If Not Directory.Exists(account.PhysicalPath) Then
                MessageBox.Show(Me, "That folder no longer exists:" & Environment.NewLine & account.PhysicalPath,
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            Process.Start("explorer.exe", """" & account.PhysicalPath & """")
        End Sub

#End Region

#Region "Helpers"

        ''' <summary>
        ''' Warns before pointing an FTP account at a folder that already holds files or is
        ''' already serving another site. Both are legitimate - an FTP account onto a web
        ''' site's content folder is ordinary hosting - but the operator should know, since
        ''' the account being created gets write access to everything already in there.
        ''' </summary>
        Private Function ConfirmFolderChoice(physicalPath As String) As Boolean
            If String.IsNullOrEmpty(physicalPath) Then Return True

            Dim notes As New List(Of String)()

            Try
                If Directory.Exists(physicalPath) Then
                    Dim existing = Directory.EnumerateFileSystemEntries(physicalPath).Take(1).Count()
                    If existing > 0 Then
                        notes.Add("The folder already contains files. This account will be able to " &
                                  "read, change and delete them.")
                    End If
                End If

                For Each entry In IisInventory.ListPathUsage()
                    If Not SafetyGuard.SamePath(entry.PhysicalPath, physicalPath) Then Continue For
                    notes.Add("That folder is already " & entry.Describe & " (" & entry.Protocols & ").")
                Next
            Catch ex As Exception
                Log("Could not inspect " & physicalPath & " before creating the account: " & ex.Message)
            End Try

            If notes.Count = 0 Then Return True

            Dim message = physicalPath & Environment.NewLine & Environment.NewLine &
                          String.Join(Environment.NewLine & Environment.NewLine, notes) & Environment.NewLine &
                          Environment.NewLine & "Create the account anyway?"

            Return MessageBox.Show(Me, message, Program.AppTitle,
                                   MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                                   MessageBoxDefaultButton.Button2) = DialogResult.Yes
        End Function

        Private Sub OfferConnectionDetails(request As NewAccountRequest)
            Dim site = IisFtp.GetSite(SelectedSiteName)
            Dim host = Environment.MachineName
            Dim port = "21"

            If site IsNot Nothing AndAlso Not String.IsNullOrEmpty(site.Bindings) Then
                ' Binding information is "ip:port:host"; "*" means every address.
                Dim parts = site.Bindings.Split(","c)(0).Trim().Split(":"c)
                If parts.Length >= 2 Then
                    If parts(0) <> "*" AndAlso parts(0).Length > 0 Then host = parts(0)
                    port = parts(1)
                End If
                If Not String.IsNullOrEmpty(site.ExternalIp4Address) Then host = site.ExternalIp4Address
            End If

            Dim details = String.Join(Environment.NewLine, New String() {
                "Server:   " & host,
                "Port:     " & port,
                "User:     " & request.UserName,
                "Password: " & request.Password,
                "Access:   " & AccountService.PermissionLabel(request.Permission),
                "Folder:   " & request.PhysicalPath})

            Dim answer = MessageBox.Show(Me,
                "Account created." & Environment.NewLine & Environment.NewLine & details & Environment.NewLine &
                Environment.NewLine & "Copy these details to the clipboard?",
                Program.AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information)

            If answer = DialogResult.Yes Then Clipboard.SetText(details)
        End Sub

        Private Sub Log(message As String)
            If txtLog.InvokeRequired Then
                txtLog.BeginInvoke(New Action(Of String)(AddressOf Log), message)
                Return
            End If
            txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") & "  " & message & Environment.NewLine)
            ActivityLog.Write(message)
        End Sub

        ''' <summary>
        ''' The message box stays readable; the log pane gets the type and stack so an
        ''' unexpected error can be traced without a debugger on the server.
        ''' </summary>
        Private Sub ShowError(context As String, ex As Exception)
            Log(context)
            Log(Program.Describe(ex))
            MessageBox.Show(Me, context & Environment.NewLine & Environment.NewLine &
                            ex.Message & Environment.NewLine & Environment.NewLine &
                            "(" & ex.GetType().FullName & " - full details in the log pane below)",
                            Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Sub

#End Region

    End Class

End Namespace
