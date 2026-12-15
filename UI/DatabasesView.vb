Imports System.Drawing
Imports System.Linq
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    ''' <summary>Databases tab: create and drop databases on a local SQL Server instance.</summary>
    Public Class DatabasesView
        Inherits UserControl

        Private ReadOnly _log As Action(Of String)
        Private _databases As New List(Of SqlDatabaseInfo)()
        Private _loadingInstances As Boolean
        Private _loaded As Boolean

        Private pnlTop As Panel
        Private cboInstances As ComboBox
        Private lblInstanceDetail As Label
        Private lblWarning As Label
        Private toolStrip As ToolStrip
        Private tsbNew As ToolStripButton
        Private tsbDrop As ToolStripButton
        Private tsbPassword As ToolStripButton
        Private tsbConnectionString As ToolStripButton
        Private tsbRefresh As ToolStripButton
        Private grid As DataGridView

        Public Sub New(log As Action(Of String))
            _log = If(log, Sub(message As String)
                           End Sub)
            InitializeComponent()
        End Sub

        Private ReadOnly Property SelectedServer As String
            Get
                Dim instance = TryCast(cboInstances.SelectedItem, SqlInstanceInfo)
                Return If(instance Is Nothing, Nothing, instance.ServerName)
            End Get
        End Property

        Private ReadOnly Property Selected As SqlDatabaseInfo
            Get
                If grid.CurrentRow Is Nothing Then Return Nothing
                Return TryCast(grid.CurrentRow.DataBoundItem, SqlDatabaseInfo)
            End Get
        End Property

        Private Sub InitializeComponent()
            Dim lblInstance As New Label With {.Text = "SQL Server:", .Location = New Point(12, 15), .AutoSize = True}
            cboInstances = New ComboBox With {.Location = New Point(88, 12), .Width = 260,
                                              .DropDownStyle = ComboBoxStyle.DropDownList}
            lblInstanceDetail = New Label With {.Location = New Point(360, 15), .AutoSize = True,
                                                .ForeColor = SystemColors.GrayText}

            pnlTop = New Panel With {.Dock = DockStyle.Top, .Height = 44, .Padding = New Padding(10, 10, 10, 6)}
            pnlTop.Controls.AddRange(New Control() {lblInstance, cboInstances, lblInstanceDetail})

            lblWarning = New Label With {
                .AutoSize = False, .BackColor = Color.FromArgb(255, 246, 214), .BorderStyle = BorderStyle.FixedSingle,
                .Dock = DockStyle.Top, .Height = 38, .Padding = New Padding(8, 6, 8, 6), .Visible = False}

            tsbNew = New ToolStripButton With {.Text = "New database", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbDrop = New ToolStripButton With {.Text = "Drop", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbPassword = New ToolStripButton With {.Text = "Reset login password", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbConnectionString = New ToolStripButton With {.Text = "Copy connection string", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbRefresh = New ToolStripButton With {.Text = "Refresh", .DisplayStyle = ToolStripItemDisplayStyle.Text}

            toolStrip = New ToolStrip With {.GripStyle = ToolStripGripStyle.Hidden}
            toolStrip.Items.AddRange(New ToolStripItem() {tsbNew, tsbDrop, New ToolStripSeparator(),
                                                          tsbPassword, tsbConnectionString,
                                                          New ToolStripSeparator(), tsbRefresh})

            grid = New DataGridView With {
                .AllowUserToAddRows = False,
                .AllowUserToDeleteRows = False,
                .AllowUserToResizeRows = False,
                .AutoGenerateColumns = False,
                .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                .BackgroundColor = SystemColors.Window,
                .BorderStyle = BorderStyle.None,
                .Dock = DockStyle.Fill,
                .EditMode = DataGridViewEditMode.EditProgrammatically,
                .MultiSelect = False,
                .ReadOnly = True,
                .RowHeadersVisible = False,
                .SelectionMode = DataGridViewSelectionMode.FullRowSelect}
            grid.Columns.AddRange(
                Column("Name", "Database", 24),
                SizeColumn(),
                Column("State", "State", 12),
                Column("RecoveryModel", "Recovery", 14),
                Column("Collation", "Collation", 26),
                Column("Owner", "Owner", 14))

            AddHandler cboInstances.SelectedIndexChanged, Sub()
                                                              If Not _loadingInstances Then Refresh_()
                                                          End Sub
            AddHandler tsbNew.Click, AddressOf CreateDatabase
            AddHandler tsbDrop.Click, AddressOf DropDatabase
            AddHandler tsbPassword.Click, AddressOf ResetPassword
            AddHandler tsbConnectionString.Click, AddressOf CopyConnectionString
            AddHandler tsbRefresh.Click, Sub() LoadInstances()
            AddHandler grid.SelectionChanged, Sub() UpdateButtons()

            Controls.Add(grid)
            Controls.Add(toolStrip)
            Controls.Add(lblWarning)
            Controls.Add(pnlTop)
        End Sub

        ''' <summary>
        ''' Connects to SQL Server the first time the tab is opened. Doing it in the
        ''' constructor made every start of the tool wait for the connection, and wait the
        ''' full connect timeout when the instance was down.
        ''' </summary>
        Public Sub EnsureLoaded()
            If _loaded Then Return
            _loaded = True
            LoadInstances()
        End Sub

        Private Shared Function Column(propertyName As String, header As String, weight As Integer) As DataGridViewTextBoxColumn
            Return New DataGridViewTextBoxColumn With {
                .DataPropertyName = propertyName,
                .HeaderText = header,
                .Name = "col" & propertyName,
                .FillWeight = weight,
                .SortMode = DataGridViewColumnSortMode.NotSortable}
        End Function

        Private Shared Function SizeColumn() As DataGridViewTextBoxColumn
            ' Not named "column": VB is case-insensitive, so it would shadow Column().
            Dim result = Column("SizeMb", "Size (MB)", 10)
            result.DefaultCellStyle.Format = "N1"
            result.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight
            Return result
        End Function

        Private Sub LoadInstances()
            _loadingInstances = True
            Try
                Dim previous = SelectedServer
                cboInstances.Items.Clear()

                Dim instances = SqlServerAdmin.ListInstances()
                For Each instance In instances
                    cboInstances.Items.Add(instance)
                Next

                If instances.Count > 0 Then
                    Dim index = instances.FindIndex(Function(i) String.Equals(i.ServerName, previous, StringComparison.OrdinalIgnoreCase))
                    cboInstances.SelectedIndex = Math.Max(index, 0)
                End If
            Catch ex As Exception
                Report("Could not list the SQL Server instances.", ex)
            Finally
                _loadingInstances = False
            End Try

            Refresh_()
        End Sub

        ''' <summary>Named with a trailing underscore so it does not hide Control.Refresh.</summary>
        Public Sub Refresh_()
            _loaded = True
            Dim server = SelectedServer
            tsbNew.Enabled = server IsNot Nothing

            If server Is Nothing Then
                _databases = New List(Of SqlDatabaseInfo)()
                grid.DataSource = Nothing
                lblInstanceDetail.Text = String.Empty
                ShowWarning("No SQL Server instance is installed on this machine.")
                UpdateButtons()
                Return
            End If

            Dim keep = If(Selected Is Nothing, Nothing, Selected.Name)
            Cursor = Cursors.WaitCursor
            Try
                Dim overview = SqlServerAdmin.LoadOverview(server)
                lblInstanceDetail.Text = overview.Description

                If overview.WindowsAuthenticationOnly Then
                    ShowWarning("This instance accepts Windows authentication only, so SQL logins cannot sign in. " &
                                "Switch it to ""SQL Server and Windows Authentication mode"" in SQL Server Management Studio " &
                                "(Server Properties > Security) and restart the SQL Server service.")
                Else
                    ShowWarning(Nothing)
                End If

                _databases = overview.Databases
                grid.DataSource = New BindingSource() With {.DataSource = _databases}

                For Each row As DataGridViewRow In grid.Rows
                    Dim database = TryCast(row.DataBoundItem, SqlDatabaseInfo)
                    If database Is Nothing Then Continue For
                    If Not String.Equals(database.State, "ONLINE", StringComparison.OrdinalIgnoreCase) Then
                        row.DefaultCellStyle.ForeColor = Color.Firebrick
                    End If
                    If String.Equals(database.Name, keep, StringComparison.OrdinalIgnoreCase) Then
                        row.Selected = True
                        grid.CurrentCell = row.Cells(0)
                    End If
                Next
            Catch ex As Exception
                lblInstanceDetail.Text = String.Empty
                ShowWarning("Could not query " & server & ": " & ex.Message)
                _log("SQL Server " & server & " is unreachable: " & ex.Message)
                grid.DataSource = Nothing
            Finally
                Cursor = Cursors.Default
                UpdateButtons()
            End Try
        End Sub

        Private Sub ShowWarning(message As String)
            lblWarning.Visible = Not String.IsNullOrEmpty(message)
            lblWarning.Text = message
        End Sub

        Private Sub UpdateButtons()
            Dim has = Selected IsNot Nothing
            tsbDrop.Enabled = has
            tsbPassword.Enabled = has
            tsbConnectionString.Enabled = has
        End Sub

        Private Sub CreateDatabase(sender As Object, e As EventArgs)
            Dim server = SelectedServer
            If server Is Nothing Then Return

            Using dialog As New NewDatabaseDialog()
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return

                Cursor = Cursors.WaitCursor
                Try
                    SqlServerAdmin.CreateDatabase(server, dialog.Request, _log)
                Catch ex As Exception
                    Cursor = Cursors.Default
                    Report("Could not create the database.", ex)
                    Refresh_()
                    Return
                Finally
                    Cursor = Cursors.Default
                End Try

                Refresh_()

                Dim summary = "Database:  " & dialog.Request.DatabaseName & Environment.NewLine &
                              "Server:    " & server
                If dialog.Request.CreateLogin Then
                    summary &= Environment.NewLine &
                               "Login:     " & dialog.Request.LoginName & Environment.NewLine &
                               "Password:  " & dialog.Request.Password & Environment.NewLine & Environment.NewLine &
                               SqlServerAdmin.BuildApplicationConnectionString(server, dialog.Request.DatabaseName,
                                                                              dialog.Request.LoginName, dialog.Request.Password)
                End If

                If MessageBox.Show(Me, "Database created." & Environment.NewLine & Environment.NewLine & summary &
                                   Environment.NewLine & Environment.NewLine & "Copy these details to the clipboard?",
                                   Program.AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information) = DialogResult.Yes Then
                    Clipboard.SetText(summary)
                End If
            End Using
        End Sub

        Private Sub DropDatabase(sender As Object, e As EventArgs)
            Dim server = SelectedServer
            Dim database = Selected
            If server Is Nothing OrElse database Is Nothing Then Return

            Dim mappedLogin As String = Nothing
            Try
                Dim logins = SqlServerAdmin.ListDatabaseLogins(server, database.Name)
                If logins.Count = 1 Then mappedLogin = logins(0)
            Catch ex As Exception
                _log("Could not read the logins for " & database.Name & ": " & ex.Message)
            End Try

            Dim consequences As New List(Of String) From {
                "Database             " & database.Name,
                "Server               " & server,
                "Size                 " & database.SizeMb.ToString("N1") & " MB",
                "",
                "Every table, row, view and stored procedure in it is destroyed.",
                "Open sessions are rolled back and disconnected.",
                "There is no Recycle Bin for this - only a backup can bring it back."
            }

            Dim loginToDrop As String = Nothing
            Using dialog As New DangerousActionDialog("Drop database",
                                                      "Drop the database '" & database.Name & "'. This cannot be undone.",
                                                      consequences.ToArray(),
                                                      database.Name,
                                                      If(mappedLogin Is Nothing, Nothing,
                                                         "Also drop the SQL login '" & mappedLogin &
                                                         "' (leave unticked if another database uses it)"))
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                If dialog.OptionChecked Then loginToDrop = mappedLogin
            End Using

            ActivityLog.WriteDestructive("Dropping database " & database.Name & " on " & server &
                                         " (drop login = " & If(loginToDrop, "no") & ").")

            Cursor = Cursors.WaitCursor
            Try
                SqlServerAdmin.DropDatabase(server, database.Name, loginToDrop, _log)
            Catch ex As Exception
                Report("Could not drop the database.", ex)
            Finally
                Cursor = Cursors.Default
            End Try
            Refresh_()
        End Sub

        Private Sub ResetPassword(sender As Object, e As EventArgs)
            Dim server = SelectedServer
            Dim database = Selected
            If server Is Nothing OrElse database Is Nothing Then Return

            Dim logins As List(Of String)
            Try
                logins = SqlServerAdmin.ListDatabaseLogins(server, database.Name)
            Catch ex As Exception
                Report("Could not read the logins for this database.", ex)
                Return
            End Try

            If logins.Count = 0 Then
                MessageBox.Show(Me, "No SQL login is mapped into '" & database.Name & "'.",
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If

            Using dialog As New PasswordDialog(logins(0))
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                Try
                    SqlServerAdmin.ResetLoginPassword(server, logins(0), dialog.Password)
                    _log("Reset the password for SQL login " & logins(0) & ".")
                    MessageBox.Show(Me, "New password for " & logins(0) & ":" & Environment.NewLine &
                                    Environment.NewLine & dialog.Password,
                                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information)
                Catch ex As Exception
                    Report("Could not reset the password.", ex)
                End Try
            End Using
        End Sub

        Private Sub CopyConnectionString(sender As Object, e As EventArgs)
            Dim server = SelectedServer
            Dim database = Selected
            If server Is Nothing OrElse database Is Nothing Then Return

            Dim login As String = Nothing
            Try
                login = SqlServerAdmin.ListDatabaseLogins(server, database.Name).FirstOrDefault()
            Catch
                ' Fall through to the integrated-security form below.
            End Try

            Dim connectionString As String
            If String.IsNullOrEmpty(login) Then
                connectionString = "Server=" & server & ";Database=" & database.Name &
                                   ";Integrated Security=True;TrustServerCertificate=True"
            Else
                ' The password is not stored anywhere, so it cannot be filled in here.
                connectionString = SqlServerAdmin.BuildApplicationConnectionString(server, database.Name, login,
                                                                                   "<password>")
            End If

            Clipboard.SetText(connectionString)
            _log("Copied a connection string for " & database.Name & " to the clipboard.")
        End Sub

        Private Sub Report(context As String, ex As Exception)
            _log(context)
            _log(Program.Describe(ex))
            MessageBox.Show(Me, context & Environment.NewLine & Environment.NewLine & ex.Message &
                            Environment.NewLine & Environment.NewLine &
                            "(" & ex.GetType().FullName & " - full details in the log pane below)",
                            Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Sub

    End Class

End Namespace
