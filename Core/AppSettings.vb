Imports System.IO
Imports System.Linq

Namespace Core

    ''' <summary>
    ''' A handful of remembered values (where wacs.exe lives, which e-mail address to
    ''' register with), kept in a flat key=value file under ProgramData so every
    ''' administrator on the box shares them. Nothing secret is ever written here.
    ''' </summary>
    Public NotInheritable Class AppSettings

        Public Const WinAcmePathKey As String = "WinAcmePath"
        Public Const ContactEmailKey As String = "ContactEmail"

        Private Sub New()
        End Sub

        Public Shared ReadOnly Property SettingsFolder As String
            Get
                Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                                    "FtpAccountManager")
            End Get
        End Property

        Public Shared ReadOnly Property SettingsFile As String
            Get
                Return Path.Combine(SettingsFolder, "settings.ini")
            End Get
        End Property

        Public Shared Function Read(key As String, defaultValue As String) As String
            Try
                If Not File.Exists(SettingsFile) Then Return defaultValue

                For Each line In File.ReadAllLines(SettingsFile)
                    Dim separator = line.IndexOf("="c)
                    If separator <= 0 Then Continue For
                    If Not String.Equals(line.Substring(0, separator).Trim(), key, StringComparison.OrdinalIgnoreCase) Then Continue For
                    Return line.Substring(separator + 1).Trim()
                Next
            Catch
                ' A missing or unreadable settings file is never worth failing over.
            End Try
            Return defaultValue
        End Function

        Public Shared Sub Write(key As String, value As String)
            Try
                Directory.CreateDirectory(SettingsFolder)

                Dim lines As New List(Of String)()
                If File.Exists(SettingsFile) Then
                    lines.AddRange(File.ReadAllLines(SettingsFile).
                        Where(Function(line)
                                  Dim separator = line.IndexOf("="c)
                                  If separator <= 0 Then Return True
                                  Return Not String.Equals(line.Substring(0, separator).Trim(), key, StringComparison.OrdinalIgnoreCase)
                              End Function))
                End If

                lines.Add(key & "=" & value)
                File.WriteAllLines(SettingsFile, lines.ToArray())
            Catch
                ' Remembering a preference is a convenience, not a requirement.
            End Try
        End Sub

    End Class

End Namespace
