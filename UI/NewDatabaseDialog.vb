Imports System.Drawing
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    Public Class NewDatabaseDialog
        Inherits Form

        Private txtDatabase As TextBox
        Private chkCreateLogin As CheckBox
        Private txtLogin As TextBox
        Private txtPassword As TextBox
        Private btnGenerate As Button
        Private chkShowPassword As CheckBox
        Private lblLogin As Label
        Private lblPassword As Label
        Private _loginEditedByUser As Boolean
        Private _suppressLoginTracking As Boolean

        Public ReadOnly Property Request As New NewDatabaseRequest()

        Public Sub New()
            InitializeComponent()
            txtPassword.Text = AccountService.GeneratePassword()
        End Sub

        Private Sub InitializeComponent()
            Dim lblDatabase As New Label With {.Text = "Database name:", .Location = New Point(16, 21), .AutoSize = True}
            txtDatabase = New TextBox With {.Location = New Point(130, 18), .Width = 220, .MaxLength = 63}

            chkCreateLogin = New CheckBox With {
                .Text = "Create a dedicated SQL login for this database (db_owner)",
                .Location = New Point(130, 50), .AutoSize = True, .Checked = True}

            lblLogin = New Label With {.Text = "Login name:", .Location = New Point(16, 83), .AutoSize = True}
            txtLogin = New TextBox With {.Location = New Point(130, 80), .Width = 220, .MaxLength = 63}

            lblPassword = New Label With {.Text = "Password:", .Location = New Point(16, 117), .AutoSize = True}
            txtPassword = New TextBox With {.Location = New Point(130, 114), .Width = 220, .UseSystemPasswordChar = True}
            btnGenerate = New Button With {.Text = "Generate", .Location = New Point(358, 113), .Size = New Size(80, 23)}
            chkShowPassword = New CheckBox With {.Text = "Show", .Location = New Point(446, 115), .AutoSize = True}

            Dim lblHint As New Label With {
                .Text = "The application connects as this login, not as sa. It owns only this one database." & Environment.NewLine &
                        "The password is shown once after creation and is never stored by this tool.",
                .Location = New Point(130, 146), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            Dim btnOk As New Button With {.Text = "Create", .Location = New Point(262, 194), .Size = New Size(84, 26),
                                          .DialogResult = DialogResult.OK}
            Dim btnCancel As New Button With {.Text = "Cancel", .Location = New Point(354, 194), .Size = New Size(84, 26),
                                              .DialogResult = DialogResult.Cancel}

            AddHandler txtDatabase.TextChanged, AddressOf DatabaseNameChanged
            AddHandler txtLogin.TextChanged, Sub()
                                                 If Not _suppressLoginTracking Then _loginEditedByUser = True
                                             End Sub
            AddHandler chkCreateLogin.CheckedChanged, AddressOf UpdateLoginFields
            AddHandler btnGenerate.Click, Sub() txtPassword.Text = AccountService.GeneratePassword()
            AddHandler chkShowPassword.CheckedChanged, Sub() txtPassword.UseSystemPasswordChar = Not chkShowPassword.Checked
            AddHandler btnOk.Click, AddressOf OkClicked

            AcceptButton = btnOk
            CancelButton = btnCancel
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(454, 234)
            Controls.AddRange(New Control() {lblDatabase, txtDatabase, chkCreateLogin, lblLogin, txtLogin,
                                             lblPassword, txtPassword, btnGenerate, chkShowPassword, lblHint,
                                             btnOk, btnCancel})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = "New database"
        End Sub

        ''' <summary>Suggests "&lt;database&gt;_user" until the login name is edited by hand.</summary>
        Private Sub DatabaseNameChanged(sender As Object, e As EventArgs)
            If _loginEditedByUser Then Return
            Dim name = txtDatabase.Text.Trim()

            _suppressLoginTracking = True
            txtLogin.Text = If(name.Length = 0, String.Empty, name & "_user")
            _suppressLoginTracking = False
        End Sub

        Private Sub UpdateLoginFields(sender As Object, e As EventArgs)
            Dim enabled = chkCreateLogin.Checked
            lblLogin.Enabled = enabled
            txtLogin.Enabled = enabled
            lblPassword.Enabled = enabled
            txtPassword.Enabled = enabled
            btnGenerate.Enabled = enabled
            chkShowPassword.Enabled = enabled
        End Sub

        Private Sub OkClicked(sender As Object, e As EventArgs)
            Dim databaseName = txtDatabase.Text.Trim()
            Dim loginName = txtLogin.Text.Trim()

            Dim problem = SqlServerAdmin.ValidateIdentifier(databaseName, "database name")
            If problem Is Nothing AndAlso chkCreateLogin.Checked Then
                problem = SqlServerAdmin.ValidateIdentifier(loginName, "login name")
                If problem Is Nothing AndAlso txtPassword.Text.Length = 0 Then problem = "Enter or generate a password."
            End If

            If problem IsNot Nothing Then
                DialogResult = DialogResult.None
                MessageBox.Show(Me, problem, Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Return
            End If

            Request.DatabaseName = databaseName
            Request.CreateLogin = chkCreateLogin.Checked
            Request.LoginName = loginName
            Request.Password = txtPassword.Text
        End Sub

    End Class

End Namespace
