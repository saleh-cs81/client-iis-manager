Imports System.Diagnostics
Imports System.Globalization

Namespace Core

    ''' <summary>
    ''' Sets an expiry date on the win-acme renewal scheduled task so that the certificate
    ''' is renewed automatically for a fixed period and then stops.
    ''' Uses schtasks.exe (always present on Windows Server) to avoid COM late binding.
    ''' </summary>
    Friend NotInheritable Class TaskSchedulerHelper

        Private Const LiveTaskName As String = "win-acme renew (acme-v02.api.letsencrypt.org)"
        Private Const StagingTaskName As String = "win-acme renew (acme-staging-v02.api.letsencrypt.org)"

        ''' <summary>
        ''' Finds the win-acme renewal task and sets its end date to
        ''' <paramref name="expiryDate"/>. Returns Nothing on success, or an explanatory
        ''' message if the task could not be found or modified.
        ''' </summary>
        Public Shared Function SetRenewalExpiry(isStaging As Boolean, expiryDate As Date) As String
            Dim taskName = If(isStaging, StagingTaskName, LiveTaskName)
            Dim fullPath = "\win-acme\" & taskName

            ' Verify the task exists first.
            Dim queryOut As String = Nothing
            Dim queryErr As String = Nothing
            If RunSchtasks("/Query /TN """ & fullPath & """ /FO LIST", queryOut, queryErr) <> 0 Then
                Return "Renewal task not found — it will be limited when win-acme creates it."
            End If

            ' schtasks /Change /ED expects MM/DD/YYYY.
            Dim endDateStr = expiryDate.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture)
            Dim changeOut As String = Nothing
            Dim changeErr As String = Nothing
            If RunSchtasks("/Change /TN """ & fullPath & """ /ED " & endDateStr, changeOut, changeErr) <> 0 Then
                Return "Could not set expiry on renewal task: " &
                       If(String.IsNullOrWhiteSpace(changeErr), changeOut, changeErr).Trim()
            End If

            Return Nothing ' success
        End Function

        Private Shared Function RunSchtasks(arguments As String, ByRef stdOut As String, ByRef stdErr As String) As Integer
            Dim info As New ProcessStartInfo("schtasks.exe", arguments) With {
                .UseShellExecute = False,
                .CreateNoWindow = True,
                .RedirectStandardOutput = True,
                .RedirectStandardError = True
            }
            Using proc As New Process() With {.StartInfo = info}
                proc.Start()
                stdOut = proc.StandardOutput.ReadToEnd()
                stdErr = proc.StandardError.ReadToEnd()
                proc.WaitForExit()
                Return proc.ExitCode
            End Using
        End Function

    End Class

End Namespace
