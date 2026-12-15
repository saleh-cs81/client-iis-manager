Imports System.ComponentModel
Imports System.Drawing
Imports System.Windows.Forms

Namespace UI

    Partial Class MainForm
        Inherits Form

        Private components As IContainer

        Friend WithEvents pnlTop As Panel
        Friend WithEvents lblSite As Label
        Friend WithEvents cboSites As ComboBox
        Friend WithEvents btnSiteSetup As Button
        Friend WithEvents btnRefresh As Button
        Friend WithEvents lblWarnings As Label
        Friend WithEvents splitMain As SplitContainer
        Friend WithEvents tabs As TabControl
        Friend WithEvents tabFtp As TabPage
        Friend WithEvents tabWeb As TabPage
        Friend WithEvents tabDatabases As TabPage
        Friend WithEvents toolStrip As ToolStrip
        Friend WithEvents tsbAdd As ToolStripButton
        Friend WithEvents tsbDelete As ToolStripButton
        Friend WithEvents tsbPassword As ToolStripButton
        Friend WithEvents tsbPermission As ToolStripDropDownButton
        Friend WithEvents tsmiReadOnly As ToolStripMenuItem
        Friend WithEvents tsmiReadWrite As ToolStripMenuItem
        Friend WithEvents tsbToggleEnabled As ToolStripButton
        Friend WithEvents tsbOpenFolder As ToolStripButton
        Friend WithEvents dgvAccounts As DataGridView
        Friend WithEvents txtLog As TextBox
        Friend WithEvents statusStrip As StatusStrip
        Friend WithEvents lblStatus As ToolStripStatusLabel

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso components IsNot Nothing Then components.Dispose()
            MyBase.Dispose(disposing)
        End Sub

        Private Sub InitializeComponent()
            components = New Container()

            pnlTop = New Panel()
            lblSite = New Label()
            cboSites = New ComboBox()
            btnSiteSetup = New Button()
            btnRefresh = New Button()
            lblWarnings = New Label()
            splitMain = New SplitContainer()
            tabs = New TabControl()
            tabFtp = New TabPage()
            tabWeb = New TabPage()
            tabDatabases = New TabPage()
            toolStrip = New ToolStrip()
            tsbAdd = New ToolStripButton()
            tsbDelete = New ToolStripButton()
            tsbPassword = New ToolStripButton()
            tsbPermission = New ToolStripDropDownButton()
            tsmiReadOnly = New ToolStripMenuItem()
            tsmiReadWrite = New ToolStripMenuItem()
            tsbToggleEnabled = New ToolStripButton()
            tsbOpenFolder = New ToolStripButton()
            dgvAccounts = New DataGridView()
            txtLog = New TextBox()
            statusStrip = New StatusStrip()
            lblStatus = New ToolStripStatusLabel()

            pnlTop.SuspendLayout()
            CType(splitMain, ISupportInitialize).BeginInit()
            splitMain.Panel1.SuspendLayout()
            splitMain.Panel2.SuspendLayout()
            splitMain.SuspendLayout()
            toolStrip.SuspendLayout()
            CType(dgvAccounts, ISupportInitialize).BeginInit()
            statusStrip.SuspendLayout()
            SuspendLayout()

            ' pnlTop
            pnlTop.Controls.Add(btnRefresh)
            pnlTop.Controls.Add(btnSiteSetup)
            pnlTop.Controls.Add(cboSites)
            pnlTop.Controls.Add(lblSite)
            pnlTop.Dock = DockStyle.Top
            pnlTop.Height = 46
            pnlTop.Padding = New Padding(10, 10, 10, 6)

            lblSite.AutoSize = True
            lblSite.Location = New Point(12, 15)
            lblSite.Text = "FTP site:"

            cboSites.DropDownStyle = ComboBoxStyle.DropDownList
            cboSites.Location = New Point(70, 11)
            cboSites.Width = 260

            btnSiteSetup.Location = New Point(340, 10)
            btnSiteSetup.Size = New Size(96, 25)
            btnSiteSetup.Text = "Site setup..."

            btnRefresh.Location = New Point(442, 10)
            btnRefresh.Size = New Size(80, 25)
            btnRefresh.Text = "Refresh"

            ' lblWarnings
            lblWarnings.AutoSize = False
            lblWarnings.BackColor = Color.FromArgb(255, 246, 214)
            lblWarnings.BorderStyle = BorderStyle.FixedSingle
            lblWarnings.Dock = DockStyle.Top
            lblWarnings.Height = 52
            lblWarnings.Padding = New Padding(8, 6, 8, 6)
            lblWarnings.Visible = False

            ' toolStrip
            toolStrip.GripStyle = ToolStripGripStyle.Hidden
            toolStrip.Items.AddRange(New ToolStripItem() {tsbAdd, tsbDelete, New ToolStripSeparator(),
                                                          tsbPassword, tsbPermission, tsbToggleEnabled,
                                                          New ToolStripSeparator(), tsbOpenFolder})

            tsbAdd.DisplayStyle = ToolStripItemDisplayStyle.Text
            tsbAdd.Text = "Add account"
            tsbDelete.DisplayStyle = ToolStripItemDisplayStyle.Text
            tsbDelete.Text = "Delete"
            tsbPassword.DisplayStyle = ToolStripItemDisplayStyle.Text
            tsbPassword.Text = "Reset password"
            tsbPermission.DisplayStyle = ToolStripItemDisplayStyle.Text
            tsbPermission.Text = "Access"
            tsbPermission.DropDownItems.AddRange(New ToolStripItem() {tsmiReadOnly, tsmiReadWrite})
            tsmiReadOnly.Text = "Read only"
            tsmiReadWrite.Text = "Read / Write"
            tsbToggleEnabled.DisplayStyle = ToolStripItemDisplayStyle.Text
            tsbToggleEnabled.Text = "Disable"
            tsbOpenFolder.DisplayStyle = ToolStripItemDisplayStyle.Text
            tsbOpenFolder.Text = "Open folder"

            ' dgvAccounts
            dgvAccounts.AllowUserToAddRows = False
            dgvAccounts.AllowUserToDeleteRows = False
            dgvAccounts.AllowUserToResizeRows = False
            dgvAccounts.AutoGenerateColumns = False
            dgvAccounts.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            dgvAccounts.BackgroundColor = SystemColors.Window
            dgvAccounts.BorderStyle = BorderStyle.None
            dgvAccounts.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing
            dgvAccounts.Dock = DockStyle.Fill
            dgvAccounts.EditMode = DataGridViewEditMode.EditProgrammatically
            dgvAccounts.MultiSelect = False
            dgvAccounts.ReadOnly = True
            dgvAccounts.RowHeadersVisible = False
            dgvAccounts.SelectionMode = DataGridViewSelectionMode.FullRowSelect
            dgvAccounts.Columns.AddRange(
                MakeColumn("UserName", "User", 12),
                MakeColumn("PhysicalPath", "Folder", 30),
                MakeColumn("FtpPermission", "FTP access", 12),
                MakeColumn("NtfsPermission", "NTFS", 12),
                MakeColumn("WindowsAccount", "Windows account", 12),
                MakeColumn("Problems", "Problems", 22))

            ' tabs - the FTP page keeps the original controls; the other two are filled in
            ' at run time because their views need the shared logger.
            tabFtp.Text = "FTP accounts"
            tabFtp.UseVisualStyleBackColor = True
            tabFtp.Padding = New Padding(0)
            ' Docked children resolve in the order they are added, so add Fill first and the
            ' Top bands afterwards, bottom-most band first.
            tabFtp.Controls.Add(dgvAccounts)
            tabFtp.Controls.Add(toolStrip)
            tabFtp.Controls.Add(lblWarnings)
            tabFtp.Controls.Add(pnlTop)

            tabWeb.Text = "Web sites"
            tabWeb.UseVisualStyleBackColor = True
            tabWeb.Padding = New Padding(0)

            tabDatabases.Text = "Databases"
            tabDatabases.UseVisualStyleBackColor = True
            tabDatabases.Padding = New Padding(0)

            tabs.Dock = DockStyle.Fill
            tabs.TabPages.AddRange(New TabPage() {tabFtp, tabWeb, tabDatabases})

            ' splitMain
            splitMain.Dock = DockStyle.Fill
            splitMain.Orientation = Orientation.Horizontal
            splitMain.Panel1.Controls.Add(tabs)
            splitMain.Panel1MinSize = 160
            splitMain.Panel2.Controls.Add(txtLog)
            splitMain.Panel2MinSize = 80
            splitMain.SplitterDistance = 340

            ' txtLog
            txtLog.BackColor = SystemColors.Window
            txtLog.BorderStyle = BorderStyle.None
            txtLog.Dock = DockStyle.Fill
            txtLog.Font = New Font("Consolas", 8.75!)
            txtLog.Multiline = True
            txtLog.ReadOnly = True
            txtLog.ScrollBars = ScrollBars.Vertical

            ' statusStrip
            statusStrip.Items.Add(lblStatus)
            lblStatus.Spring = True
            lblStatus.TextAlign = ContentAlignment.MiddleLeft

            ' MainForm
            AutoScaleDimensions = New SizeF(6.0!, 13.0!)
            AutoScaleMode = AutoScaleMode.Font
            ClientSize = New Size(1000, 620)
            Controls.Add(splitMain)
            Controls.Add(statusStrip)
            MinimumSize = New Size(880, 520)
            StartPosition = FormStartPosition.CenterScreen
            Text = "IIS FTP Account Manager"

            pnlTop.ResumeLayout(False)
            pnlTop.PerformLayout()
            splitMain.Panel1.ResumeLayout(False)
            splitMain.Panel1.PerformLayout()
            splitMain.Panel2.ResumeLayout(False)
            splitMain.Panel2.PerformLayout()
            CType(splitMain, ISupportInitialize).EndInit()
            splitMain.ResumeLayout(False)
            toolStrip.ResumeLayout(False)
            toolStrip.PerformLayout()
            CType(dgvAccounts, ISupportInitialize).EndInit()
            statusStrip.ResumeLayout(False)
            statusStrip.PerformLayout()
            ResumeLayout(False)
            PerformLayout()
        End Sub

        Private Shared Function MakeColumn(propertyName As String, header As String, weight As Integer) As DataGridViewTextBoxColumn
            Return New DataGridViewTextBoxColumn With {
                .DataPropertyName = propertyName,
                .HeaderText = header,
                .Name = "col" & propertyName,
                .FillWeight = weight,
                .SortMode = DataGridViewColumnSortMode.NotSortable
            }
        End Function

    End Class

End Namespace
