Imports System.Linq
Imports System.Security.Principal
Imports System.Windows.Forms
Imports FtpAccountManager.Core
Imports FtpAccountManager.UI

Module Program

    Public Const AppTitle As String = "Client IIS Manager"

    <STAThread>
    Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        AddHandler Application.ThreadException, AddressOf OnThreadException
        AddHandler AppDomain.CurrentDomain.UnhandledException, AddressOf OnUnhandledException

        ' Elevation is still needed when using FTP/Web site tabs, but not for SSL certificate
        ' export (PFX file). Warn but let the user continue.
        If Not IsElevated() Then
            MessageBox.Show("This tool is not running as administrator." & Environment.NewLine & Environment.NewLine &
                            "FTP accounts, web sites and databases require elevation. " &
                            "The SSL certificate tab works without it.",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End If

        ' IIS checks are deferred to each tab — the app opens regardless so the SSL
        ' certificate tab can be used even on machines without IIS.
        Application.Run(New MainForm())
    End Sub

    Public Function IsElevated() As Boolean
        Using identity = WindowsIdentity.GetCurrent()
            Return New WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)
        End Using
    End Function

    Private Sub OnThreadException(sender As Object, e As Threading.ThreadExceptionEventArgs)
        ShowFatal(e.Exception)
    End Sub

    Private Sub OnUnhandledException(sender As Object, e As UnhandledExceptionEventArgs)
        ShowFatal(TryCast(e.ExceptionObject, Exception))
    End Sub

    Private Sub ShowFatal(ex As Exception)
        MessageBox.Show(Describe(ex), AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error)
    End Sub

    ''' <summary>
    ''' Full detail for an error: every message in the chain, the exception types, and the
    ''' stack. A bare message is not enough to tell which assembly raised it - and on a
    ''' server the IIS copy of Microsoft.Web.Administration in the GAC wins over the one
    ''' shipped alongside the exe, so the type and stack are what identify the real source.
    ''' </summary>
    Public Function Describe(ex As Exception) As String
        If ex Is Nothing Then Return "An unknown error occurred."

        Dim builder As New Text.StringBuilder()
        Dim current = ex
        While current IsNot Nothing
            builder.AppendLine(current.GetType().FullName & ": " & current.Message)
            current = current.InnerException
        End While

        If Not String.IsNullOrEmpty(ex.StackTrace) Then
            builder.AppendLine()
            builder.AppendLine(ex.StackTrace)
        End If
        Return builder.ToString().TrimEnd()
    End Function

End Module
