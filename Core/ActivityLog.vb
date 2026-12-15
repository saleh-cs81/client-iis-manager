Imports System.IO
Imports System.Text

Namespace Core

    ''' <summary>
    ''' Appends every logged action to a file under ProgramData.
    '''
    ''' The log pane was previously the only record of what the tool had done, and it lived
    ''' in a TextBox - closing the window erased the evidence of a destructive operation.
    ''' This file survives, and records who did it and on which machine.
    ''' </summary>
    Public NotInheritable Class ActivityLog

        Private Shared ReadOnly Gate As New Object()

        Private Sub New()
        End Sub

        Public Shared ReadOnly Property LogFolder As String
            Get
                Return Path.Combine(AppSettings.SettingsFolder, "logs")
            End Get
        End Property

        Public Shared ReadOnly Property CurrentFile As String
            Get
                Return Path.Combine(LogFolder, "activity-" & DateTime.Now.ToString("yyyy-MM") & ".log")
            End Get
        End Property

        Public Shared Sub Write(message As String)
            If String.IsNullOrEmpty(message) Then Return

            Try
                SyncLock Gate
                    Directory.CreateDirectory(LogFolder)

                    Dim line As New StringBuilder()
                    line.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"))
                    line.Append("  ").Append(Environment.UserName)
                    line.Append("  ").Append(message.Replace(Environment.NewLine, " | "))

                    File.AppendAllText(CurrentFile, line.ToString() & Environment.NewLine, Encoding.UTF8)
                End SyncLock
            Catch
                ' Logging must never be the reason an operation fails.
            End Try
        End Sub

        ''' <summary>A visible banner in the file, so destructive actions stand out.</summary>
        Public Shared Sub WriteDestructive(message As String)
            Write("*** " & message)
        End Sub

    End Class

End Namespace
