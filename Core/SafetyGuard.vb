Imports System.IO
Imports System.Linq
Imports Microsoft.VisualBasic.FileIO

Namespace Core

    ''' <summary>
    ''' Decides whether a folder may be deleted, and does the deleting.
    '''
    ''' This exists because an earlier version of this tool would recursively hard-delete
    ''' whatever folder an FTP account happened to point at - including a folder that was
    ''' also a live web site's content root - on a single Yes click, with no Recycle Bin
    ''' and no trace afterwards. Every refusal below is a case that should never have been
    ''' reachable.
    ''' </summary>
    Public NotInheritable Class SafetyGuard

        Private Sub New()
        End Sub

#Region "Path helpers"

        ''' <summary>Absolute, environment-expanded, no trailing separator (except a drive root).</summary>
        Public Shared Function Normalize(value As String) As String
            ' Parameter is "value", not "path": VB is case-insensitive, so a parameter
            ' called "path" shadows System.IO.Path for the whole method body.
            If String.IsNullOrWhiteSpace(value) Then Return String.Empty

            Dim expanded = Environment.ExpandEnvironmentVariables(value.Trim())
            Dim full As String
            Try
                full = Path.GetFullPath(expanded)
            Catch
                Return expanded
            End Try

            If IsDriveRoot(full) Then Return full
            Return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        End Function

        Private Shared Function IsDriveRoot(full As String) As Boolean
            Dim root = Path.GetPathRoot(full)
            Return Not String.IsNullOrEmpty(root) AndAlso
                   String.Equals(full.TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar,
                                 root, StringComparison.OrdinalIgnoreCase)
        End Function

        Public Shared Function SamePath(left As String, right As String) As Boolean
            Return String.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase)
        End Function

        ''' <summary>True when <paramref name="ancestor"/> contains <paramref name="descendant"/>.</summary>
        Public Shared Function Contains(ancestor As String, descendant As String) As Boolean
            Dim a = Normalize(ancestor)
            Dim d = Normalize(descendant)
            If a.Length = 0 OrElse d.Length = 0 Then Return False
            If Not a.EndsWith(Path.DirectorySeparatorChar) Then a &= Path.DirectorySeparatorChar
            Return d.StartsWith(a, StringComparison.OrdinalIgnoreCase)
        End Function

#End Region

#Region "Deletion policy"

        Private Shared Function SystemFolders() As List(Of String)
            Dim folders As New List(Of String)()
            For Each folder In New Environment.SpecialFolder() {
                Environment.SpecialFolder.Windows,
                Environment.SpecialFolder.System,
                Environment.SpecialFolder.SystemX86,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolder.UserProfile}
                Try
                    Dim path = Environment.GetFolderPath(folder)
                    If Not String.IsNullOrEmpty(path) Then folders.Add(Normalize(path))
                Catch
                End Try
            Next

            ' The shared web root itself, as opposed to a site folder underneath it.
            folders.Add(Normalize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "..", "..", "inetpub")))
            folders.Add(Normalize("C:\inetpub"))
            folders.Add(Normalize("C:\inetpub\wwwroot"))
            Return folders
        End Function

        ''' <summary>
        ''' Returns why this folder must not be deleted, or Nothing when deleting it is
        ''' allowed. <paramref name="expectedUse"/> is the one IIS entry that belongs to the
        ''' thing being deleted, so it does not count as "somebody else is using this".
        ''' </summary>
        Public Shared Function BlockedReason(physicalPath As String,
                                             Optional expectedSite As String = Nothing,
                                             Optional expectedVirtualPath As String = Nothing) As String
            Dim target = Normalize(physicalPath)
            If target.Length = 0 Then Return "No folder was given."

            ' Checked before existence, so the verdict never depends on whether the folder
            ' happens to be there at the moment it is asked about.
            If IsDriveRoot(target) Then
                Return "'" & target & "' is the root of a drive."
            End If

            For Each systemFolder In SystemFolders()
                If String.Equals(target, systemFolder, StringComparison.OrdinalIgnoreCase) Then
                    Return "'" & target & "' is a Windows or IIS system folder."
                End If
                If Contains(target, systemFolder) Then
                    Return "'" & target & "' contains the system folder '" & systemFolder & "'."
                End If
            Next

            ' Nothing there means nothing to destroy.
            If Not Directory.Exists(target) Then Return Nothing

            Dim usage As List(Of IisPathUsage)
            Try
                usage = IisInventory.ListPathUsage()
            Catch
                ' If IIS cannot be read, refuse rather than guess.
                Return "The IIS configuration could not be read, so it is not possible to confirm " &
                       "that '" & target & "' is unused. Delete it by hand if you are sure."
            End Try

            For Each entry In usage
                Dim isExpected = expectedSite IsNot Nothing AndAlso
                                 String.Equals(entry.SiteName, expectedSite, StringComparison.OrdinalIgnoreCase) AndAlso
                                 String.Equals(entry.VirtualPath, expectedVirtualPath, StringComparison.OrdinalIgnoreCase)
                If isExpected Then Continue For

                If SamePath(entry.PhysicalPath, target) Then
                    Return "'" & target & "' is " & entry.Describe & " (" & entry.Protocols & ")."
                End If

                If Contains(target, entry.PhysicalPath) Then
                    Return "'" & target & "' contains " & entry.Describe & ", at '" &
                           Normalize(entry.PhysicalPath) & "'."
                End If
            Next

            Return Nothing
        End Function

#End Region

#Region "Deletion"

        ''' <summary>
        ''' Moves a folder to the Recycle Bin. Where that is not possible - a volume with no
        ''' Recycle Bin, or a file in use - it throws rather than falling back to a permanent
        ''' delete. Failing loudly is the right outcome; quietly destroying the files instead
        ''' is precisely the behaviour this class exists to prevent.
        ''' </summary>
        Public Shared Function DeleteFolder(physicalPath As String, log As Action(Of String)) As String
            Dim target = Normalize(physicalPath)

            Try
                FileSystem.DeleteDirectory(target, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin,
                                           UICancelOption.ThrowException)
                log?.Invoke("Moved folder " & target & " to the Recycle Bin.")
                Return "moved to the Recycle Bin"
            Catch ex As OperationCanceledException
                log?.Invoke("Folder deletion of " & target & " was cancelled.")
                Throw
            Catch ex As Exception
                log?.Invoke("Could not move " & target & " to the Recycle Bin (" & ex.Message & ").")
                Throw
            End Try
        End Function

#End Region

    End Class

End Namespace
