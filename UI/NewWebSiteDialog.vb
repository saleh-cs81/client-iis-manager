Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    Public Class NewWebSiteDialog
        Inherits Form

        Private txtName As TextBox
        Private txtPath As TextBox
        Private txtIp As TextBox
        Private numPort As NumericUpDown
        Private txtHost As TextBox
        Private cboPool As ComboBox
        Private cboRuntime As ComboBox
        Private chkGrantAccess As CheckBox
        Private _pathEditedByUser As Boolean
        Private _suppressPathTracking As Boolean
        Private _hostEditedByUser As Boolean
        Private _suppressHostTracking As Boolean

        Public ReadOnly Property Request As New NewWebSiteRequest()

        Public Sub New()
            InitializeComponent()
        End Sub

        Private Sub InitializeComponent()
            Dim lblName As New Label With {.Text = "Site name:", .Location = New Point(16, 21), .AutoSize = True}
            txtName = New TextBox With {.Location = New Point(130, 18), .Width = 240}

            Dim lblPath As New Label With {.Text = "Content folder:", .Location = New Point(16, 55), .AutoSize = True}
            txtPath = New TextBox With {.Location = New Point(130, 52), .Width = 240}
            Dim btnBrowse As New Button With {.Text = "Browse...", .Location = New Point(378, 51), .Size = New Size(84, 23)}

            Dim lblIp As New Label With {.Text = "IP address:", .Location = New Point(16, 89), .AutoSize = True}
            txtIp = New TextBox With {.Location = New Point(130, 86), .Width = 110, .Text = "*"}
            Dim lblPort As New Label With {.Text = "Port:", .Location = New Point(252, 89), .AutoSize = True}
            numPort = New NumericUpDown With {.Location = New Point(292, 86), .Width = 78,
                                              .Minimum = 1, .Maximum = 65535, .Value = 80}

            Dim lblHost As New Label With {.Text = "Host name:", .Location = New Point(16, 123), .AutoSize = True}
            txtHost = New TextBox With {.Location = New Point(130, 120), .Width = 240}
            Dim lblHostHint As New Label With {
                .Text = "Optional. Set it to serve several sites on port 80, e.g. www.contoso.com.",
                .Location = New Point(130, 144), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            Dim lblPool As New Label With {.Text = "Application pool:", .Location = New Point(16, 175), .AutoSize = True}
            cboPool = New ComboBox With {.Location = New Point(130, 172), .Width = 240, .DropDownStyle = ComboBoxStyle.DropDown}

            Dim lblRuntime As New Label With {.Text = ".NET runtime:", .Location = New Point(16, 209), .AutoSize = True}
            cboRuntime = New ComboBox With {.Location = New Point(130, 206), .Width = 240,
                                            .DropDownStyle = ComboBoxStyle.DropDownList}
            cboRuntime.Items.AddRange(New Object() {"v4.0 (.NET Framework 4.x)", "v2.0 (.NET Framework 2.0/3.5)",
                                                    "No Managed Code (static, PHP, .NET Core)"})
            cboRuntime.SelectedIndex = 0

            chkGrantAccess = New CheckBox With {
                .Text = "Grant the pool identity and IIS_IUSRS read access to the folder",
                .Location = New Point(130, 238), .AutoSize = True, .Checked = True}

            Dim lblHint As New Label With {
                .Text = "The pool runs as IIS AppPool\<pool name>. Read access is enough for static content" & Environment.NewLine &
                        "and ASP.NET; grant write only on the specific folders that need uploads.",
                .Location = New Point(130, 262), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            Dim btnOk As New Button With {.Text = "Create", .Location = New Point(286, 306), .Size = New Size(84, 26),
                                          .DialogResult = DialogResult.OK}
            Dim btnCancel As New Button With {.Text = "Cancel", .Location = New Point(378, 306), .Size = New Size(84, 26),
                                              .DialogResult = DialogResult.Cancel}

            AddHandler txtName.TextChanged, AddressOf NameChanged
            AddHandler txtPath.TextChanged, Sub()
                                                If Not _suppressPathTracking Then _pathEditedByUser = True
                                            End Sub
            AddHandler txtHost.TextChanged, Sub()
                                                If Not _suppressHostTracking Then _hostEditedByUser = True
                                            End Sub
            AddHandler btnBrowse.Click, AddressOf BrowseForFolder
            AddHandler btnOk.Click, AddressOf OkClicked

            AcceptButton = btnOk
            CancelButton = btnCancel
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(478, 346)
            Controls.AddRange(New Control() {lblName, txtName, lblPath, txtPath, btnBrowse,
                                             lblIp, txtIp, lblPort, numPort, lblHost, txtHost, lblHostHint,
                                             lblPool, cboPool, lblRuntime, cboRuntime, chkGrantAccess, lblHint,
                                             btnOk, btnCancel})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = "New web site"

            LoadApplicationPools()
        End Sub

        Private Sub LoadApplicationPools()
            Try
                For Each pool In IisWeb.ListApplicationPools()
                    cboPool.Items.Add(pool)
                Next
            Catch
                ' Listing pools is a convenience; a new pool name can still be typed.
            End Try
        End Sub

        ''' <summary>Keeps folder and pool in step with the site name until they are edited.</summary>
        Private Sub NameChanged(sender As Object, e As EventArgs)
            Dim name = txtName.Text.Trim()
            cboPool.Text = name

            ' A site named like a domain almost certainly wants that as its host header.
            ' Without one the binding is a bare *:80:, which collides with the catch-all
            ' Default Web Site and cannot start.
            If Not _hostEditedByUser Then
                _suppressHostTracking = True
                txtHost.Text = If(LooksLikeHostName(name), name, String.Empty)
                _suppressHostTracking = False
            End If

            If _pathEditedByUser Then Return

            _suppressPathTracking = True
            txtPath.Text = If(name.Length = 0, String.Empty, Path.Combine("C:\inetpub", name))
            _suppressPathTracking = False
        End Sub

        Private Shared Function LooksLikeHostName(value As String) As Boolean
            If value.Length = 0 OrElse Not value.Contains(".") Then Return False
            If value.StartsWith(".") OrElse value.EndsWith(".") Then Return False
            Return value.All(Function(c) Char.IsLetterOrDigit(c) OrElse c = "."c OrElse c = "-"c)
        End Function

        Private Sub BrowseForFolder(sender As Object, e As EventArgs)
            Using dialog As New FolderBrowserDialog()
                dialog.Description = "Choose the content folder for this site."
                dialog.ShowNewFolderButton = True
                If Directory.Exists(txtPath.Text) Then dialog.SelectedPath = txtPath.Text
                If dialog.ShowDialog(Me) = DialogResult.OK Then txtPath.Text = dialog.SelectedPath
            End Using
        End Sub

        Private Sub OkClicked(sender As Object, e As EventArgs)
            Dim name = txtName.Text.Trim()
            Dim folder = txtPath.Text.Trim()
            Dim problem As String = Nothing

            If name.Length = 0 Then
                problem = "Enter a site name."
            ElseIf folder.Length = 0 OrElse Not Path.IsPathRooted(folder) Then
                problem = "Enter a full path for the content folder, for example C:\inetpub\contoso."
            ElseIf cboPool.Text.Trim().Length = 0 Then
                problem = "Enter an application pool name."
            End If

            If problem IsNot Nothing Then
                DialogResult = DialogResult.None
                MessageBox.Show(Me, problem, Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            Request.SiteName = name
            Request.PhysicalPath = Path.GetFullPath(folder)
            Request.IpAddress = txtIp.Text.Trim()
            Request.Port = CInt(numPort.Value)
            Request.HostName = txtHost.Text.Trim()
            Request.ApplicationPoolName = cboPool.Text.Trim()
            Request.ManagedRuntimeVersion = IisWeb.RuntimeVersions(cboRuntime.SelectedIndex)
            Request.GrantApplicationPoolAccess = chkGrantAccess.Checked
        End Sub

    End Class

End Namespace
