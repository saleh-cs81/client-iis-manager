Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Security.Principal

Namespace Core

    ''' <summary>
    ''' Thin LSA wrapper for granting/revoking user-rights assignments (the things
    ''' secpol.msc calls "User Rights Assignment"). Used to stop FTP-only accounts from
    ''' being usable as console or RDP logons.
    '''
    ''' Deliberately does NOT touch SeDenyNetworkLogonRight: IIS FTP basic authentication
    ''' logs the user on with a network logon type, so denying it would break FTP itself.
    ''' </summary>
    Public NotInheritable Class AccountRights

        Public Const DenyInteractive As String = "SeDenyInteractiveLogonRight"
        Public Const DenyRemoteInteractive As String = "SeDenyRemoteInteractiveLogonRight"

        Private Const POLICY_CREATE_ACCOUNT As Integer = &H10
        Private Const POLICY_LOOKUP_NAMES As Integer = &H800
        Private Const POLICY_VIEW_LOCAL_INFORMATION As Integer = &H1

        Private Const STATUS_SUCCESS As UInteger = 0UI
        Private Const STATUS_OBJECT_NAME_NOT_FOUND As UInteger = &HC0000034UI

        Private Sub New()
        End Sub

        <StructLayout(LayoutKind.Sequential)>
        Private Structure LSA_UNICODE_STRING
            Public Length As UShort
            Public MaximumLength As UShort
            Public Buffer As IntPtr
        End Structure

        <StructLayout(LayoutKind.Sequential)>
        Private Structure LSA_OBJECT_ATTRIBUTES
            Public Length As Integer
            Public RootDirectory As IntPtr
            Public ObjectName As IntPtr
            Public Attributes As Integer
            Public SecurityDescriptor As IntPtr
            Public SecurityQualityOfService As IntPtr
        End Structure

        <DllImport("advapi32.dll", SetLastError:=True)>
        Private Shared Function LsaOpenPolicy(systemName As IntPtr,
                                              ByRef objectAttributes As LSA_OBJECT_ATTRIBUTES,
                                              desiredAccess As Integer,
                                              ByRef policyHandle As IntPtr) As UInteger
        End Function

        <DllImport("advapi32.dll", SetLastError:=True)>
        Private Shared Function LsaAddAccountRights(policyHandle As IntPtr,
                                                    accountSid As Byte(),
                                                    userRights As LSA_UNICODE_STRING(),
                                                    countOfRights As Integer) As UInteger
        End Function

        <DllImport("advapi32.dll", SetLastError:=True)>
        Private Shared Function LsaRemoveAccountRights(policyHandle As IntPtr,
                                                       accountSid As Byte(),
                                                       allRights As Boolean,
                                                       userRights As LSA_UNICODE_STRING(),
                                                       countOfRights As Integer) As UInteger
        End Function

        <DllImport("advapi32.dll", SetLastError:=True)>
        Private Shared Function LsaEnumerateAccountRights(policyHandle As IntPtr,
                                                          accountSid As Byte(),
                                                          ByRef userRights As IntPtr,
                                                          ByRef countOfRights As Integer) As UInteger
        End Function

        <DllImport("advapi32.dll")>
        Private Shared Function LsaClose(objectHandle As IntPtr) As UInteger
        End Function

        <DllImport("advapi32.dll")>
        Private Shared Function LsaFreeMemory(buffer As IntPtr) As UInteger
        End Function

        <DllImport("advapi32.dll")>
        Private Shared Function LsaNtStatusToWinError(status As UInteger) As Integer
        End Function

        Public Shared Sub Grant(accountName As String, ParamArray rights As String())
            ModifyRights(accountName, rights, granting:=True)
        End Sub

        Public Shared Sub Revoke(accountName As String, ParamArray rights As String())
            ModifyRights(accountName, rights, granting:=False)
        End Sub

        ''' <summary>Returns the rights currently assigned to the account, empty if none.</summary>
        Public Shared Function Enumerate(accountName As String) As List(Of String)
            Dim sidBytes = GetSidBytes(accountName)
            Dim policy = OpenPolicy(POLICY_LOOKUP_NAMES Or POLICY_VIEW_LOCAL_INFORMATION)
            Dim results As New List(Of String)()
            Dim buffer As IntPtr = IntPtr.Zero
            Try
                Dim count As Integer = 0
                Dim status = LsaEnumerateAccountRights(policy, sidBytes, buffer, count)
                If status = STATUS_OBJECT_NAME_NOT_FOUND Then Return results
                ThrowOnFailure(status, "LsaEnumerateAccountRights")

                Dim itemSize = Marshal.SizeOf(GetType(LSA_UNICODE_STRING))
                For i = 0 To count - 1
                    Dim item = DirectCast(Marshal.PtrToStructure(New IntPtr(buffer.ToInt64() + CLng(i) * itemSize),
                                                                 GetType(LSA_UNICODE_STRING)), LSA_UNICODE_STRING)
                    results.Add(Marshal.PtrToStringUni(item.Buffer, item.Length \ 2))
                Next
            Finally
                If buffer <> IntPtr.Zero Then LsaFreeMemory(buffer)
                LsaClose(policy)
            End Try
            Return results
        End Function

        Public Shared Function HasRight(accountName As String, right As String) As Boolean
            Return Enumerate(accountName).Any(Function(r) String.Equals(r, right, StringComparison.OrdinalIgnoreCase))
        End Function

        Private Shared Sub ModifyRights(accountName As String, rights As String(), granting As Boolean)
            If rights Is Nothing OrElse rights.Length = 0 Then Return

            Dim sidBytes = GetSidBytes(accountName)
            Dim policy = OpenPolicy(POLICY_CREATE_ACCOUNT Or POLICY_LOOKUP_NAMES)
            Dim native(rights.Length - 1) As LSA_UNICODE_STRING
            Try
                For i = 0 To rights.Length - 1
                    native(i) = ToLsaString(rights(i))
                Next

                Dim status As UInteger
                If granting Then
                    status = LsaAddAccountRights(policy, sidBytes, native, rights.Length)
                    ThrowOnFailure(status, "LsaAddAccountRights")
                Else
                    status = LsaRemoveAccountRights(policy, sidBytes, False, native, rights.Length)
                    If status <> STATUS_OBJECT_NAME_NOT_FOUND Then ThrowOnFailure(status, "LsaRemoveAccountRights")
                End If
            Finally
                For i = 0 To native.Length - 1
                    If native(i).Buffer <> IntPtr.Zero Then Marshal.FreeHGlobal(native(i).Buffer)
                Next
                LsaClose(policy)
            End Try
        End Sub

        Private Shared Function OpenPolicy(desiredAccess As Integer) As IntPtr
            Dim attributes As New LSA_OBJECT_ATTRIBUTES()
            attributes.Length = Marshal.SizeOf(GetType(LSA_OBJECT_ATTRIBUTES))
            Dim handle As IntPtr = IntPtr.Zero
            ThrowOnFailure(LsaOpenPolicy(IntPtr.Zero, attributes, desiredAccess, handle), "LsaOpenPolicy")
            Return handle
        End Function

        Private Shared Function GetSidBytes(accountName As String) As Byte()
            Dim sid As SecurityIdentifier
            If accountName.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase) Then
                sid = New SecurityIdentifier(accountName)
            Else
                sid = LocalUsers.ResolveSid(accountName)
            End If
            Dim bytes(sid.BinaryLength - 1) As Byte
            sid.GetBinaryForm(bytes, 0)
            Return bytes
        End Function

        Private Shared Function ToLsaString(value As String) As LSA_UNICODE_STRING
            Return New LSA_UNICODE_STRING With {
                .Buffer = Marshal.StringToHGlobalUni(value),
                .Length = CUShort(value.Length * 2),
                .MaximumLength = CUShort((value.Length + 1) * 2)
            }
        End Function

        Private Shared Sub ThrowOnFailure(status As UInteger, apiName As String)
            If status = STATUS_SUCCESS Then Return
            Dim win32 = LsaNtStatusToWinError(status)
            Throw New ComponentModel.Win32Exception(win32, apiName & " failed (NTSTATUS 0x" & status.ToString("X8") & ").")
        End Sub

    End Class

End Namespace
