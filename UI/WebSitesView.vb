Imports System.ComponentModel
Imports System.Diagnostics
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    ''' <summary>Web sites tab: create, delete, start/stop IIS sites and their pools.</summary>
    Public Class WebSitesView
        Inherits UserControl

        Private ReadOnly _log As Action(Of String)
        Private _sites As New List(Of WebSiteInfo)()
        Private _loaded As Boolean
        Private _iisAvailable As Boolean = True

        Private toolStrip As ToolStrip
        Private tsbNew As ToolStripButton
        Private tsbDelete As ToolStripButton
        Private tsbCertificate As ToolStripButton
        Private tsbToggle As ToolStripButton
        Private tsbRecycle As ToolStripButton
        Private tsbBrowse As ToolStripButton
        Private tsbOpenFolder As ToolStripButton
        Private tsbRefresh As ToolStripButton
        Private grid As DataGridView

        Public Sub New(log As Action(Of String))
            _log = If(log, Sub(message As String)
                           End Sub)
            InitializeComponent()
        End Sub

        Private ReadOnly Property Selected As WebSiteInfo
            Get
                If grid.CurrentRow Is Nothing Then Return Nothing
                Return TryCast(grid.CurrentRow.DataBoundItem, WebSiteInfo)
            End Get
        End Property

        Private tsbGetCertStandalone As ToolStripButton

        Private Sub InitializeComponent()
            tsbNew = New ToolStripButton With {.Text = "New web site", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbDelete = New ToolStripButton With {.Text = "Delete", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbCertificate = New ToolStripButton With {.Text = "Let's Encrypt...", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbToggle = New ToolStripButton With {.Text = "Stop", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbRecycle = New ToolStripButton With {.Text = "Recycle pool", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbBrowse = New ToolStripButton With {.Text = "Open in browser", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbOpenFolder = New ToolStripButton With {.Text = "Open folder", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbRefresh = New ToolStripButton With {.Text = "Refresh", .DisplayStyle = ToolStripItemDisplayStyle.Text}
            tsbGetCertStandalone = New ToolStripButton With {
                .Text = "Get SSL certificate (PFX)...",
                .DisplayStyle = ToolStripItemDisplayStyle.Text,
                .ToolTipText = "Get a Let's Encrypt certificate and save it as a PFX file — no IIS required"}

            toolStrip = New ToolStrip With {.GripStyle = ToolStripGripStyle.Hidden}
            toolStrip.Items.AddRange(New ToolStripItem() {tsbNew, tsbDelete, New ToolStripSeparator(),
                                                          tsbCertificate, New ToolStripSeparator(),
                                                          tsbToggle, tsbRecycle, New ToolStripSeparator(),
                                                          tsbBrowse, tsbOpenFolder, New ToolStripSeparator(),
                                                          tsbGetCertStandalone, New ToolStripSeparator(), tsbRefresh})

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
                Column("Name", "Site", 16),
                Column("State", "State", 9),
                Column("Bindings", "Bindings", 24),
                Column("PhysicalPath", "Folder", 26),
                Column("ApplicationPool", "App pool", 14),
                Column("ManagedRuntime", "Runtime", 13))

            AddHandler tsbNew.Click, AddressOf CreateSite
            AddHandler tsbDelete.Click, AddressOf DeleteSite
            AddHandler tsbCertificate.Click, AddressOf RequestCertificate
            AddHandler tsbGetCertStandalone.Click, AddressOf RequestCertificateStandalone
            AddHandler tsbToggle.Click, AddressOf ToggleSite
            AddHandler tsbRecycle.Click, AddressOf RecyclePool
            AddHandler tsbBrowse.Click, AddressOf BrowseSite
            AddHandler tsbOpenFolder.Click, AddressOf OpenFolder
            AddHandler tsbRefresh.Click, Sub() Refresh_()
            AddHandler grid.SelectionChanged, Sub() UpdateButtons()

            Controls.Add(grid)
            Controls.Add(toolStrip)
        End Sub

        Private Shared Function Column(propertyName As String, header As String, weight As Integer) As DataGridViewTextBoxColumn
            Return New DataGridViewTextBoxColumn With {
                .DataPropertyName = propertyName,
                .HeaderText = header,
                .Name = "col" & propertyName,
                .FillWeight = weight,
                .SortMode = DataGridViewColumnSortMode.NotSortable}
        End Function

        ''' <summary>Reads IIS the first time the tab is opened, and not again after that.</summary>
        Public Sub EnsureLoaded()
            If _loaded Then Return
            _loaded = True
            Refresh_()
        End Sub

        ''' <summary>Named with a trailing underscore so it does not hide Control.Refresh.</summary>
        Public Sub Refresh_()
            _loaded = True
            Dim keep = If(Selected Is Nothing, Nothing, Selected.Name)
            Cursor = Cursors.WaitCursor
            Try
                _sites = IisWeb.ListWebSites()
                grid.DataSource = New BindingSource() With {.DataSource = _sites}

                For Each row As DataGridViewRow In grid.Rows
                    Dim site = TryCast(row.DataBoundItem, WebSiteInfo)
                    If site Is Nothing Then Continue For
                    If Not String.Equals(site.State, "Started", StringComparison.OrdinalIgnoreCase) Then
                        row.DefaultCellStyle.ForeColor = Color.Firebrick
                    End If
                    If String.Equals(site.Name, keep, StringComparison.OrdinalIgnoreCase) Then
                        row.Selected = True
                        grid.CurrentCell = row.Cells(0)
                    End If
                Next
            Catch ex As Exception
                ' Silently log IIS-unavailable errors (COM not registered = no IIS).
                _iisAvailable = False
                _log("Web sites not available: " & ex.Message)
            Finally
                Cursor = Cursors.Default
                UpdateButtons()
            End Try
        End Sub

        Private Sub UpdateButtons()
            Dim site = Selected
            Dim has = _iisAvailable AndAlso site IsNot Nothing
            tsbNew.Enabled = _iisAvailable
            tsbDelete.Enabled = has
            tsbCertificate.Enabled = has
            tsbToggle.Enabled = has
            tsbRecycle.Enabled = has AndAlso Not String.IsNullOrEmpty(site?.ApplicationPool)
            tsbBrowse.Enabled = has
            tsbOpenFolder.Enabled = has AndAlso Not String.IsNullOrEmpty(site?.PhysicalPath)
            tsbToggle.Text = If(has AndAlso String.Equals(site.State, "Started", StringComparison.OrdinalIgnoreCase), "Stop", "Start")
            ' Show standalone PFX button only when IIS is not available.
            tsbGetCertStandalone.Visible = Not _iisAvailable
        End Sub

        Private Sub CreateSite(sender As Object, e As EventArgs)
            Using dialog As New NewWebSiteDialog()
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                Cursor = Cursors.WaitCursor
                Try
                    IisWeb.CreateWebSite(dialog.Request, _log)
                Catch ex As Exception
                    Cursor = Cursors.Default
                    Report("Could not create the web site.", ex)
                    Refresh_()
                    Return
                Finally
                    Cursor = Cursors.Default
                End Try

                Refresh_()
                MessageBox.Show(Me, "Web site created." & Environment.NewLine & Environment.NewLine &
                                "Site:    " & dialog.Request.SiteName & Environment.NewLine &
                                "Binding: " & dialog.Request.BindingInformation & Environment.NewLine &
                                "Folder:  " & dialog.Request.PhysicalPath & Environment.NewLine &
                                "Pool:    " & dialog.Request.ApplicationPoolName,
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information)
            End Using
        End Sub

        Private Sub DeleteSite(sender As Object, e As EventArgs)
            Dim site = Selected
            If site Is Nothing Then Return

            Dim consequences As New List(Of String) From {
                "Site                 " & site.Name,
                "Bindings             " & site.Bindings,
                "",
                "Content folder       " & site.PhysicalPath,
                "The content folder and every file in it are LEFT UNTOUCHED."
            }

            Dim optionText As String = Nothing
            If Not String.IsNullOrEmpty(site.ApplicationPool) Then
                optionText = "Also remove the application pool '" & site.ApplicationPool &
                             "' (kept anyway if another site uses it)"
            End If

            Dim removePool As Boolean
            Using dialog As New DangerousActionDialog("Delete web site",
                                                      "Delete the IIS web site '" & site.Name & "'. This cannot be undone.",
                                                      consequences.ToArray(),
                                                      site.Name,
                                                      optionText)
                If dialog.ShowDialog(Me) <> DialogResult.OK Then Return
                removePool = dialog.OptionChecked
            End Using

            ActivityLog.WriteDestructive("Deleting web site " & site.Name & " (remove pool = " & removePool & ").")

            Cursor = Cursors.WaitCursor
            Try
                IisWeb.DeleteWebSite(site.Name, removePool, _log)
            Catch ex As Exception
                Report("Could not delete the web site.", ex)
            Finally
                Cursor = Cursors.Default
            End Try
            Refresh_()
        End Sub

        Private Sub RequestCertificate(sender As Object, e As EventArgs)
            Dim site = Selected
            If site Is Nothing Then Return

            Using dialog As New CertificateDialog(site, _log)
                dialog.ShowDialog(Me)
                ' A successful run adds an https binding, so the row is now out of date.
                If dialog.CertificateIssued Then Refresh_()
            End Using
        End Sub

        ''' <summary>Opens the certificate dialog with an empty site — usable without IIS to export a PFX file.</summary>
        Private Sub RequestCertificateStandalone(sender As Object, e As EventArgs)
            Dim emptySite As New WebSiteInfo With {.Name = "", .Id = 0}
            Using dialog As New CertificateDialog(emptySite, _log)
                dialog.ShowDialog(Me)
            End Using
        End Sub

        Private Sub ToggleSite(sender As Object, e As EventArgs)
            Dim site = Selected
            If site Is Nothing Then Return
            Dim start = Not String.Equals(site.State, "Started", StringComparison.OrdinalIgnoreCase)
            Try
                IisWeb.SetSiteRunning(site.Name, start)
                _log(If(start, "Started ", "Stopped ") & "web site " & site.Name & ".")
            Catch ex As Exception
                Report("Could not change the site state.", ex)
            End Try
            Refresh_()
        End Sub

        Private Sub RecyclePool(sender As Object, e As EventArgs)
            Dim site = Selected
            If site Is Nothing OrElse String.IsNullOrEmpty(site.ApplicationPool) Then Return
            Try
                IisWeb.RecycleApplicationPool(site.ApplicationPool)
                _log("Recycled application pool " & site.ApplicationPool & ".")
            Catch ex As Exception
                Report("Could not recycle the application pool.", ex)
            End Try
        End Sub

        Private Sub BrowseSite(sender As Object, e As EventArgs)
            Dim site = Selected
            If site Is Nothing Then Return

            ' Binding information is "ip:port:host"; a host header is what the browser needs,
            ' otherwise localhost on the bound port is the closest usable address.
            Dim first = site.Bindings.Split(","c)(0).Trim()
            Dim scheme = If(first.StartsWith("https", StringComparison.OrdinalIgnoreCase), "https", "http")
            Dim parts = first.Substring(first.IndexOf(" "c) + 1).Split(":"c)
            If parts.Length < 2 Then Return

            Dim host = If(parts.Length >= 3 AndAlso parts(2).Length > 0, parts(2), "localhost")
            Process.Start(scheme & "://" & host & ":" & parts(1) & "/")
        End Sub

        Private Sub OpenFolder(sender As Object, e As EventArgs)
            Dim site = Selected
            If site Is Nothing OrElse String.IsNullOrEmpty(site.PhysicalPath) Then Return
            Dim expanded = Environment.ExpandEnvironmentVariables(site.PhysicalPath)
            If Not Directory.Exists(expanded) Then
                MessageBox.Show(Me, "That folder no longer exists:" & Environment.NewLine & expanded,
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If
            Process.Start("explorer.exe", """" & expanded & """")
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
