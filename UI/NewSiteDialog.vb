Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Namespace UI

    Public Class NewSiteDialog
        Inherits Form

        Private txtName As TextBox
        Private txtRoot As TextBox
        Private txtIp As TextBox
        Private numPort As NumericUpDown

        Public ReadOnly Property SiteName As String
            Get
                Return txtName.Text.Trim()
            End Get
        End Property

        Public ReadOnly Property RootPath As String
            Get
                Return txtRoot.Text.Trim()
            End Get
        End Property

        ''' <summary>IIS binding information: "ip:port:host". "*" accepts every local address.</summary>
        Public ReadOnly Property BindingInformation As String
            Get
                Dim address = txtIp.Text.Trim()
                If address.Length = 0 Then address = "*"
                Return address & ":" & CInt(numPort.Value) & ":"
            End Get
        End Property

        Public Sub New()
            InitializeComponent()
        End Sub

        Private Sub InitializeComponent()
            Dim lblName As New Label With {.Text = "Site name:", .Location = New Point(16, 21), .AutoSize = True}
            txtName = New TextBox With {.Location = New Point(110, 18), .Width = 220, .Text = "FTP"}

            Dim lblRoot As New Label With {.Text = "Root folder:", .Location = New Point(16, 55), .AutoSize = True}
            txtRoot = New TextBox With {.Location = New Point(110, 52), .Width = 220, .Text = "C:\ftproot"}
            Dim btnBrowse As New Button With {.Text = "Browse...", .Location = New Point(338, 51), .Size = New Size(84, 23)}

            Dim lblIp As New Label With {.Text = "IP address:", .Location = New Point(16, 89), .AutoSize = True}
            txtIp = New TextBox With {.Location = New Point(110, 86), .Width = 120, .Text = "*"}

            Dim lblPort As New Label With {.Text = "Port:", .Location = New Point(248, 89), .AutoSize = True}
            numPort = New NumericUpDown With {.Location = New Point(286, 86), .Width = 70,
                                              .Minimum = 1, .Maximum = 65535, .Value = 21}

            Dim lblHint As New Label With {
                .Text = "Per-account folders live under the root folder, one virtual directory each." & Environment.NewLine &
                        "Isolation and basic authentication are configured automatically.",
                .Location = New Point(110, 114), .AutoSize = True, .ForeColor = SystemColors.GrayText}

            Dim btnOk As New Button With {.Text = "Create", .Location = New Point(246, 162), .Size = New Size(84, 26),
                                          .DialogResult = DialogResult.OK}
            Dim btnCancel As New Button With {.Text = "Cancel", .Location = New Point(338, 162), .Size = New Size(84, 26),
                                              .DialogResult = DialogResult.Cancel}

            AddHandler btnBrowse.Click, Sub()
                                            Using dialog As New FolderBrowserDialog()
                                                dialog.Description = "Choose the FTP site root folder."
                                                dialog.ShowNewFolderButton = True
                                                If Directory.Exists(txtRoot.Text) Then dialog.SelectedPath = txtRoot.Text
                                                If dialog.ShowDialog(Me) = DialogResult.OK Then txtRoot.Text = dialog.SelectedPath
                                            End Using
                                        End Sub

            AddHandler btnOk.Click, Sub()
                                        Dim problem As String = Nothing
                                        If SiteName.Length = 0 Then
                                            problem = "Enter a site name."
                                        ElseIf RootPath.Length = 0 OrElse Not Path.IsPathRooted(RootPath) Then
                                            problem = "Enter a full path for the root folder, for example D:\ftproot."
                                        End If
                                        If problem IsNot Nothing Then
                                            DialogResult = DialogResult.None
                                            MessageBox.Show(Me, problem, Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                                        End If
                                    End Sub

            AcceptButton = btnOk
            CancelButton = btnCancel
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(438, 202)
            Controls.AddRange(New Control() {lblName, txtName, lblRoot, txtRoot, btnBrowse, lblIp, txtIp,
                                             lblPort, numPort, lblHint, btnOk, btnCancel})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = "New FTP site"
        End Sub

    End Class

End Namespace
