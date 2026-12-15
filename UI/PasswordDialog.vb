Imports System.Drawing
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    Public Class PasswordDialog
        Inherits Form

        Private txtPassword As TextBox
        Private chkShow As CheckBox

        Public ReadOnly Property Password As String
            Get
                Return txtPassword.Text
            End Get
        End Property

        Public Sub New(userName As String)
            InitializeComponent(userName)
            txtPassword.Text = AccountService.GeneratePassword()
        End Sub

        Private Sub InitializeComponent(userName As String)
            Dim lblPrompt As New Label With {.Text = "New password for " & userName & ":", .Location = New Point(16, 18), .AutoSize = True}
            txtPassword = New TextBox With {.Location = New Point(16, 42), .Width = 240, .UseSystemPasswordChar = True}
            Dim btnGenerate As New Button With {.Text = "Generate", .Location = New Point(264, 41), .Size = New Size(80, 23)}
            chkShow = New CheckBox With {.Text = "Show", .Location = New Point(352, 43), .AutoSize = True}

            Dim btnOk As New Button With {.Text = "OK", .Location = New Point(232, 82), .Size = New Size(84, 26),
                                          .DialogResult = DialogResult.OK}
            Dim btnCancel As New Button With {.Text = "Cancel", .Location = New Point(324, 82), .Size = New Size(84, 26),
                                              .DialogResult = DialogResult.Cancel}

            AddHandler btnGenerate.Click, Sub() txtPassword.Text = AccountService.GeneratePassword()
            AddHandler chkShow.CheckedChanged, Sub() txtPassword.UseSystemPasswordChar = Not chkShow.Checked
            AddHandler btnOk.Click, Sub()
                                        If txtPassword.Text.Length = 0 Then
                                            DialogResult = DialogResult.None
                                            MessageBox.Show(Me, "Enter or generate a password.", Program.AppTitle,
                                                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
                                        End If
                                    End Sub

            AcceptButton = btnOk
            CancelButton = btnCancel
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(424, 122)
            Controls.AddRange(New Control() {lblPrompt, txtPassword, btnGenerate, chkShow, btnOk, btnCancel})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = "Reset password"
        End Sub

    End Class

End Namespace
