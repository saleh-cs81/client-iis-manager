Imports System.Drawing
Imports System.Windows.Forms
Imports FtpAccountManager.Core

Namespace UI

    ''' <summary>
    ''' The single confirmation used before anything destructive. It requires the exact name
    ''' to be typed and the delete password to be entered, states precisely what will be
    ''' destroyed, and refuses outright where a guard says the target must not be touched.
    '''
    ''' A Yes button is far too cheap for an operation that cannot be undone.
    ''' </summary>
    Public Class DangerousActionDialog
        Inherits Form

        Private ReadOnly _confirmWord As String

        Private txtConfirm As TextBox
        Private txtPassword As TextBox
        Private chkOption As CheckBox

        ''' <summary>Whether the optional extra action (usually "also delete the folder") was accepted.</summary>
        Public ReadOnly Property OptionChecked As Boolean
            Get
                Return chkOption IsNot Nothing AndAlso chkOption.Enabled AndAlso chkOption.Checked
            End Get
        End Property

        ''' <param name="consequences">One line per thing that will happen.</param>
        ''' <param name="confirmWord">The exact text the operator must type.</param>
        ''' <param name="optionText">Optional extra action, shown as a checkbox.</param>
        ''' <param name="optionBlockedReason">When set, the extra action is refused and this says why.</param>
        Public Sub New(caption As String,
                       headline As String,
                       consequences As String(),
                       confirmWord As String,
                       Optional optionText As String = Nothing,
                       Optional optionBlockedReason As String = Nothing)
            _confirmWord = confirmWord
            InitializeComponent(caption, headline, consequences, confirmWord, optionText, optionBlockedReason)
        End Sub

        Private Sub InitializeComponent(caption As String,
                                        headline As String,
                                        consequences As String(),
                                        confirmWord As String,
                                        optionText As String,
                                        optionBlockedReason As String)
            Dim lblHeadline As New Label With {
                .Text = headline,
                .Location = New Point(16, 16), .Size = New Size(508, 40),
                .ForeColor = Color.Firebrick,
                .Font = New Font(SystemFonts.MessageBoxFont, FontStyle.Bold)}

            Dim txtConsequences As New TextBox With {
                .Location = New Point(16, 60), .Size = New Size(508, 96),
                .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical,
                .BackColor = SystemColors.Control, .BorderStyle = BorderStyle.FixedSingle,
                .Text = String.Join(Environment.NewLine, consequences)}

            Dim nextTop = 168

            If Not String.IsNullOrEmpty(optionText) Then
                chkOption = New CheckBox With {
                    .Text = optionText, .Location = New Point(16, nextTop), .Size = New Size(508, 20)}
                nextTop += 24

                If Not String.IsNullOrEmpty(optionBlockedReason) Then
                    chkOption.Enabled = False
                    chkOption.Checked = False

                    Dim lblBlocked As New Label With {
                        .Text = "Refused: " & optionBlockedReason,
                        .Location = New Point(34, nextTop), .Size = New Size(490, 46),
                        .ForeColor = Color.Firebrick,
                        .BackColor = Color.FromArgb(255, 246, 214),
                        .BorderStyle = BorderStyle.FixedSingle,
                        .Padding = New Padding(6, 4, 6, 4)}
                    Controls.Add(lblBlocked)
                    nextTop += 54
                End If

                Controls.Add(chkOption)
            End If

            Dim lblConfirm As New Label With {
                .Text = "Type " & confirmWord & " to confirm:",
                .Location = New Point(16, nextTop + 4), .AutoSize = True}
            txtConfirm = New TextBox With {.Location = New Point(16, nextTop + 24), .Width = 260}
            nextTop += 56

            Dim lblPassword As New Label With {
                .Text = "Delete password:", .Location = New Point(16, nextTop + 4), .AutoSize = True}
            txtPassword = New TextBox With {.Location = New Point(16, nextTop + 24), .Width = 260,
                                            .UseSystemPasswordChar = True}
            nextTop += 60

            Dim btnDelete As New Button With {
                .Text = "Delete", .Location = New Point(332, nextTop), .Size = New Size(92, 28),
                .DialogResult = DialogResult.OK}
            Dim btnCancel As New Button With {
                .Text = "Cancel", .Location = New Point(432, nextTop), .Size = New Size(92, 28),
                .DialogResult = DialogResult.Cancel}

            AddHandler btnDelete.Click, AddressOf ValidateAndClose

            AcceptButton = btnDelete
            CancelButton = btnCancel
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(540, nextTop + 44)
            Controls.AddRange(New Control() {lblHeadline, txtConsequences, lblConfirm, txtConfirm,
                                             lblPassword, txtPassword, btnDelete, btnCancel})
            FormBorderStyle = FormBorderStyle.FixedDialog
            MaximizeBox = False
            MinimizeBox = False
            ShowInTaskbar = False
            StartPosition = FormStartPosition.CenterParent
            Text = caption
        End Sub

        Private Sub ValidateAndClose(sender As Object, e As EventArgs)
            If Not String.Equals(txtConfirm.Text.Trim(), _confirmWord, StringComparison.OrdinalIgnoreCase) Then
                DialogResult = DialogResult.None
                MessageBox.Show(Me, "Type " & _confirmWord & " exactly, to confirm what is being deleted.",
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
                txtConfirm.Focus()
                txtConfirm.SelectAll()
                Return
            End If

            If Not DeleteGuard.Verify(txtPassword.Text) Then
                DialogResult = DialogResult.None
                ActivityLog.Write("Delete password rejected for '" & _confirmWord & "'.")
                MessageBox.Show(Me, "That is not the delete password.",
                                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
                txtPassword.Clear()
                txtPassword.Focus()
                Return
            End If
        End Sub

    End Class

End Namespace
