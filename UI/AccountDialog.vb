Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    ''' <summary>Collects everything needed to create one FTP account.</summary>
    Public Class AccountDialog
        Inherits Form

        Private ReadOnly _siteRootPath As String
        Private _folderEditedByUser As Boolean

        Private txtUserName As TextBox
        Private txtPassword As TextBox
        Private btnGenerate As Button
        Private chkShowPassword As CheckBox
        Private txtFolder As TextBox
        Private btnBrowse As Button
        Private rdoReadOnly As RadioButton
        Private rdoReadWrite As RadioButton
        Private chkDenyLogon As CheckBox
        Private btnOk As Button
        Private btnCancel As Button

        Public ReadOnly Property Request As New NewAccountRequest()

        Public Sub New(siteRootPath As String)
            _siteRootPath = siteRootPath
            InitializeComponent()
            txtPassword.Text = AccountService.GeneratePassword()
        End Sub

        Private Sub InitializeComponent()
            Dim lblUser As New Label With {.Text = "User name:", .Location = New Point(16, 21), .AutoSize = True}
            txtUserName = New TextBox With {.Location = New Point(120, 18), .Width = 200, .MaxLength = 20}

            Dim lblPassword As New Label With {.Text = "Password:", .Location = New Point(16, 55), .AutoSize = True}
            txtPassword = New TextBox With {.Location = New Point(120, 52), .Width = 200}
            btnGenerate = New Button With {.Text = "Generate", .Location = New Point(328, 51), .Size = New Size(80, 23)}
            chkShowPassword = New CheckBox With {.Text = "Show", .Location = New Point(416, 53), .AutoSize = True}

            Dim lblFolder As New Label With {.Text = "Folder:", .Location = New Point(16, 89), .AutoSize = True}
            txtFolder = New TextBox With {.Location = New Point(120, 86), .Width = 288}
            btnBrowse = New Button With {.Text = "Browse...", .Location = New Point(416, 85), .Size = New Size(80, 23)}

            Dim grpAccess As New GroupBox With {.Text = "Access", .Location = New Point(120, 118), .Size = New Size(376, 52)}
            rdoReadOnly = New RadioButton With {.Text = "Read only (download)", .Location = New Point(12, 21), .AutoSize = True}
            rdoReadWrite = New RadioButton With {.Text = "Read / Write (upload, delete)", .Location = New Point(180, 21),
                                                 .AutoSize = True, .Checked = True}
            grpAccess.Controls.AddRange(New Control() {rdoReadOnly, rdoReadWrite})

            chkDenyLogon = New CheckBox With {
                .Text = "Block console and Remote Desktop sign-in for this account",
                .Location = New Point(120, 180), .AutoSize = True, .Checked = True}

            Dim lblHint As New Label With {
                .Text = "The account is a local Windows user. It gets a virtual directory named after itself" & Environment.NewLine &
                        "on the FTP site, and NTFS rights on the folder above - nothing else.",
                .Location = New Point(120, 206), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            btnOk = New Button With {.Text = "Create", .Location = New Point(320, 258), .Size = New Size(84, 26),
                                     .DialogResult = DialogResult.OK}
            btnCancel = New Button With {.Text = "Cancel", .Location = New Point(412, 258), .Size = New Size(84, 26),
                                         .DialogResult = DialogResult.Cancel}

            AddHandler txtUserName.TextChanged, AddressOf UserNameChanged
            AddHandler txtFolder.TextChanged, AddressOf FolderChanged
            AddHandler btnGenerate.Click, Sub() txtPassword.Text = AccountService.GeneratePassword()
            AddHandler chkShowPassword.CheckedChanged, Sub() txtPassword.UseSystemPasswordChar = Not chkShowPassword.Checked
            AddHandler btnBrowse.Click, AddressOf BrowseForFolder
            AddHandler btnOk.Click, AddressOf OkClicked

            txtPassword.UseSystemPasswordChar = True

            AcceptButton = btnOk
            CancelButton = btnCancel
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(512, 298)
            Controls.AddRange(New Control() {lblUser, txtUserName, lblPassword, txtPassword, btnGenerate, chkShowPassword,
                                             lblFolder, txtFolder, btnBrowse, grpAccess, chkDenyLogon, lblHint,
                                             btnOk, btnCancel})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = "New FTP account"
        End Sub

        ''' <summary>Keeps the folder in step with the user name until the user edits it themselves.</summary>
        Private Sub UserNameChanged(sender As Object, e As EventArgs)
            If _folderEditedByUser OrElse String.IsNullOrEmpty(_siteRootPath) Then Return
            Dim name = txtUserName.Text.Trim()
            Dim suggestion = If(name.Length = 0, String.Empty, Path.Combine(_siteRootPath, name))

            RemoveHandler txtFolder.TextChanged, AddressOf FolderChanged
            txtFolder.Text = suggestion
            AddHandler txtFolder.TextChanged, AddressOf FolderChanged
        End Sub

        Private Sub FolderChanged(sender As Object, e As EventArgs)
            _folderEditedByUser = True
        End Sub

        Private Sub BrowseForFolder(sender As Object, e As EventArgs)
            Using dialog As New FolderBrowserDialog()
                dialog.Description = "Choose the folder this account may access."
                dialog.ShowNewFolderButton = True
                If Directory.Exists(txtFolder.Text) Then dialog.SelectedPath = txtFolder.Text
                If dialog.ShowDialog(Me) = DialogResult.OK Then txtFolder.Text = dialog.SelectedPath
            End Using
        End Sub

        Private Sub OkClicked(sender As Object, e As EventArgs)
            Dim userName = txtUserName.Text.Trim()
            Dim folder = txtFolder.Text.Trim()

            Dim problem = AccountService.ValidateUserName(userName)
            If problem Is Nothing Then problem = AccountService.ValidateFolder(folder)
            If problem Is Nothing AndAlso txtPassword.Text.Length = 0 Then problem = "Enter or generate a password."

            If problem IsNot Nothing Then
                DialogResult = DialogResult.None
                MessageBox.Show(Me, problem, Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            Request.UserName = userName
            Request.Password = txtPassword.Text
            Request.PhysicalPath = Path.GetFullPath(folder)
            Request.Permission = If(rdoReadWrite.Checked, FtpPermission.ReadWriteAccess, FtpPermission.ReadOnlyAccess)
            Request.DenyInteractiveLogon = chkDenyLogon.Checked
        End Sub

    End Class

End Namespace
