Imports System.Security.Cryptography
Imports System.Text

Namespace Core

    ''' <summary>
    ''' The password that must be typed before anything destructive runs.
    '''
    ''' Stored as a salted SHA-256 hash rather than a plain string on purpose: a literal
    ''' compiled into a .NET assembly is readable by anyone who decompiles the exe, which
    ''' takes about ten seconds. The hash is not a secret and reveals nothing useful.
    '''
    ''' This is a guard against an accidental click, not a security boundary - anyone who
    ''' can run this tool is already an administrator of the server and could do the same
    ''' damage through IIS Manager or Explorer. Its job is to make destruction deliberate.
    ''' </summary>
    Public NotInheritable Class DeleteGuard

        Private Const Salt As String = "FtpAccountManager.DeleteGuard.v1"
        Private Const PasswordHash As String = "up7Zg3dIAKPSXxM1/t++Z3wUIY5cpfzQEe0i9RgdhIc="

        Private Sub New()
        End Sub

        Public Shared Function Verify(password As String) As Boolean
            If String.IsNullOrEmpty(password) Then Return False
            Return FixedTimeEquals(Hash(password), PasswordHash)
        End Function

        Private Shared Function Hash(password As String) As String
            Using hasher = SHA256.Create()
                Return Convert.ToBase64String(hasher.ComputeHash(Encoding.UTF8.GetBytes(Salt & ":" & password)))
            End Using
        End Function

        ''' <summary>Compares without returning early, so timing reveals nothing.</summary>
        Private Shared Function FixedTimeEquals(left As String, right As String) As Boolean
            If left.Length <> right.Length Then Return False

            Dim difference = 0
            For i = 0 To left.Length - 1
                difference = difference Or (AscW(left(i)) Xor AscW(right(i)))
            Next
            Return difference = 0
        End Function

    End Class

End Namespace
