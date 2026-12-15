Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

Namespace Core

    Public NotInheritable Class SqlInstanceInfo
        ''' <summary>Registry instance name: "MSSQLSERVER" for the default instance.</summary>
        Public Property InstanceName As String

        ''' <summary>What goes in a connection string: "." or ".\SQLEXPRESS".</summary>
        Public Property ServerName As String

        Public Overrides Function ToString() As String
            If String.Equals(InstanceName, "MSSQLSERVER", StringComparison.OrdinalIgnoreCase) Then
                Return ServerName & "   (default instance)"
            End If
            Return ServerName
        End Function
    End Class

    Public NotInheritable Class SqlDatabaseInfo
        Public Property Name As String
        Public Property SizeMb As Decimal
        Public Property RecoveryModel As String
        Public Property Collation As String
        Public Property State As String
        Public Property Owner As String
    End Class

    ''' <summary>One round trip's worth of state for the Databases tab.</summary>
    Public NotInheritable Class SqlServerOverview
        Public Property Description As String
        Public Property WindowsAuthenticationOnly As Boolean
        Public Property Databases As List(Of SqlDatabaseInfo)

        Public Sub New()
            Description = String.Empty
            Databases = New List(Of SqlDatabaseInfo)()
        End Sub
    End Class

    Public NotInheritable Class NewDatabaseRequest
        Public Property DatabaseName As String
        Public Property CreateLogin As Boolean
        Public Property LoginName As String
        Public Property Password As String
    End Class

    ''' <summary>
    ''' Database provisioning against a local SQL Server, using the elevated Windows
    ''' identity already running the tool - no credentials are entered or stored anywhere.
    ''' That account must be a sysadmin on the instance.
    '''
    ''' Every identifier that reaches T-SQL is validated against <see cref="IdentifierPattern"/>
    ''' first and then bracket-quoted; passwords go in as escaped literals because
    ''' CREATE LOGIN will not take a parameter.
    ''' </summary>
    Public NotInheritable Class SqlServerAdmin

        Private Const InstanceRegistryPath As String = "SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL"
        Private Const CommandTimeoutSeconds As Integer = 60

        Private Shared ReadOnly IdentifierPattern As New Regex("^[A-Za-z_][A-Za-z0-9_]{0,62}$", RegexOptions.Compiled)

        Private Sub New()
        End Sub

#Region "Instances"

        ''' <summary>SQL Server instances installed on this machine, from the registry.</summary>
        Public Shared Function ListInstances() As List(Of SqlInstanceInfo)
            Dim instances As New List(Of SqlInstanceInfo)()

            Using baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                Using key = baseKey.OpenSubKey(InstanceRegistryPath)
                    If key Is Nothing Then Return instances
                    For Each instanceName In key.GetValueNames()
                        instances.Add(New SqlInstanceInfo With {
                            .InstanceName = instanceName,
                            .ServerName = If(String.Equals(instanceName, "MSSQLSERVER", StringComparison.OrdinalIgnoreCase),
                                             ".", ".\" & instanceName)
                        })
                    Next
                End Using
            End Using

            Return instances.OrderBy(Function(i) i.ServerName, StringComparer.OrdinalIgnoreCase).ToList()
        End Function

        Public Shared Function IsSqlServerInstalled() As Boolean
            Return ListInstances().Count > 0
        End Function

        ''' <summary>Product version and edition, or throws if the instance is unreachable.</summary>
        Public Shared Function DescribeInstance(serverName As String) As String
            ' SERVERPROPERTY returns sql_variant, which will not concatenate or convert
            ' implicitly - every value has to be CAST before it is combined.
            Const sql =
                "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)) + N' ' + " &
                "       CAST(SERVERPROPERTY('Edition') AS nvarchar(128))"

            Return Convert.ToString(ExecuteScalar(serverName, "master", sql), CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' True when the instance only accepts Windows authentication - in that case a SQL
        ''' login can be created but will never be able to connect.
        ''' </summary>
        Public Shared Function IsWindowsAuthenticationOnly(serverName As String) As Boolean
            Dim value = ExecuteScalar(serverName, "master", "SELECT CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS int)")
            If value Is Nothing OrElse value Is DBNull.Value Then Return False
            Return Convert.ToInt32(value, CultureInfo.InvariantCulture) = 1
        End Function

#End Region

#Region "Read"

        ''' <summary>
        ''' Version banner, authentication mode and the database list over a single
        ''' connection. Three separate calls meant three connections, and against a named
        ''' instance each one pays SQL Browser resolution before it can even start.
        ''' </summary>
        Public Shared Function LoadOverview(serverName As String) As SqlServerOverview
            Dim overview As New SqlServerOverview()

            Using connection = Connect(serverName, "master")
                Using command As New SqlCommand(InstanceInfoSql, connection)
                    command.CommandTimeout = CommandTimeoutSeconds
                    Using reader = command.ExecuteReader()
                        If reader.Read() Then
                            overview.Description = If(reader.IsDBNull(0), String.Empty, reader.GetString(0))
                            overview.WindowsAuthenticationOnly = Not reader.IsDBNull(1) AndAlso reader.GetInt32(1) = 1
                        End If
                    End Using
                End Using

                overview.Databases = ReadDatabases(connection)
            End Using

            Return overview
        End Function

        Private Const InstanceInfoSql As String =
            "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(128)) + N' ' + " &
            "       CAST(SERVERPROPERTY('Edition') AS nvarchar(128)), " &
            "       CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS int)"

        Public Shared Function ListDatabases(serverName As String) As List(Of SqlDatabaseInfo)
            Using connection = Connect(serverName, "master")
                Return ReadDatabases(connection)
            End Using
        End Function

        Private Shared Function ReadDatabases(connection As SqlConnection) As List(Of SqlDatabaseInfo)
            Const sql =
                "SELECT d.name, " &
                "       CAST(ISNULL(SUM(CAST(mf.size AS bigint)) * 8.0 / 1024.0, 0) AS decimal(18,2)) AS SizeMb, " &
                "       d.recovery_model_desc, d.collation_name, d.state_desc, " &
                "       SUSER_SNAME(d.owner_sid) AS OwnerName " &
                "FROM sys.databases d " &
                "LEFT JOIN sys.master_files mf ON mf.database_id = d.database_id " &
                "WHERE d.database_id > 4 " &
                "GROUP BY d.name, d.recovery_model_desc, d.collation_name, d.state_desc, d.owner_sid " &
                "ORDER BY d.name"

            Dim databases As New List(Of SqlDatabaseInfo)()
            Using command As New SqlCommand(sql, connection)
                command.CommandTimeout = CommandTimeoutSeconds
                Using reader = command.ExecuteReader()
                    While reader.Read()
                        databases.Add(New SqlDatabaseInfo With {
                            .Name = reader.GetString(0),
                            .SizeMb = reader.GetDecimal(1),
                            .RecoveryModel = ReadNullableString(reader, 2),
                            .Collation = ReadNullableString(reader, 3),
                            .State = ReadNullableString(reader, 4),
                            .Owner = ReadNullableString(reader, 5)
                        })
                    End While
                End Using
            End Using
            Return databases
        End Function

        Public Shared Function DatabaseExists(serverName As String, databaseName As String) As Boolean
            Using connection = Connect(serverName, "master")
                Using command As New SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @name", connection)
                    command.Parameters.AddWithValue("@name", databaseName)
                    Return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0
                End Using
            End Using
        End Function

        Public Shared Function LoginExists(serverName As String, loginName As String) As Boolean
            Using connection = Connect(serverName, "master")
                Using command As New SqlCommand("SELECT COUNT(*) FROM sys.server_principals WHERE name = @name AND type = 'S'", connection)
                    command.Parameters.AddWithValue("@name", loginName)
                    Return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0
                End Using
            End Using
        End Function

        ''' <summary>SQL logins mapped into the database, so delete can offer to remove them too.</summary>
        Public Shared Function ListDatabaseLogins(serverName As String, databaseName As String) As List(Of String)
            Const sql =
                "SELECT p.name FROM sys.database_principals p " &
                "WHERE p.type = 'S' AND p.principal_id > 4 " &
                "  AND EXISTS (SELECT 1 FROM sys.server_principals s WHERE s.sid = p.sid AND s.type = 'S')"

            Dim logins As New List(Of String)()
            Using connection = Connect(serverName, databaseName)
                Using command As New SqlCommand(sql, connection)
                    Using reader = command.ExecuteReader()
                        While reader.Read()
                            logins.Add(reader.GetString(0))
                        End While
                    End Using
                End Using
            End Using
            Return logins
        End Function

#End Region

#Region "Write"

        ''' <summary>
        ''' Creates the database and, optionally, a dedicated SQL login mapped into it as
        ''' db_owner. If the login step fails the database is dropped again, so a failed
        ''' attempt leaves nothing behind.
        ''' </summary>
        Public Shared Sub CreateDatabase(serverName As String, request As NewDatabaseRequest, log As Action(Of String))
            Dim nameError = ValidateIdentifier(request.DatabaseName, "database name")
            If nameError IsNot Nothing Then Throw New ArgumentException(nameError)

            If request.CreateLogin Then
                Dim loginError = ValidateIdentifier(request.LoginName, "login name")
                If loginError IsNot Nothing Then Throw New ArgumentException(loginError)
                If String.IsNullOrEmpty(request.Password) Then Throw New ArgumentException("Enter a password for the SQL login.")
                If LoginExists(serverName, request.LoginName) Then
                    Throw New InvalidOperationException("SQL login '" & request.LoginName & "' already exists on " & serverName & ".")
                End If
            End If

            If DatabaseExists(serverName, request.DatabaseName) Then
                Throw New InvalidOperationException("Database '" & request.DatabaseName & "' already exists on " & serverName & ".")
            End If

            ExecuteNonQuery(serverName, "master", "CREATE DATABASE " & Bracket(request.DatabaseName))
            log?.Invoke("Created database " & request.DatabaseName & " on " & serverName & ".")

            If Not request.CreateLogin Then Return

            Try
                ExecuteNonQuery(serverName, "master",
                    "CREATE LOGIN " & Bracket(request.LoginName) &
                    " WITH PASSWORD = " & Literal(request.Password) &
                    ", DEFAULT_DATABASE = " & Bracket(request.DatabaseName) &
                    ", CHECK_POLICY = ON")
                log?.Invoke("Created SQL login " & request.LoginName & ".")

                ExecuteNonQuery(serverName, request.DatabaseName,
                    "CREATE USER " & Bracket(request.LoginName) & " FOR LOGIN " & Bracket(request.LoginName))
                ExecuteNonQuery(serverName, request.DatabaseName,
                    "ALTER ROLE db_owner ADD MEMBER " & Bracket(request.LoginName))
                log?.Invoke("Mapped " & request.LoginName & " into " & request.DatabaseName & " as db_owner.")

            Catch ex As Exception
                log?.Invoke("Failed: " & ex.Message & " - rolling back.")
                Try
                    DropDatabase(serverName, request.DatabaseName, Nothing, Nothing)
                Catch cleanupError As Exception
                    log?.Invoke("Warning: could not drop " & request.DatabaseName & " during rollback - " & cleanupError.Message)
                End Try
                Try
                    If LoginExists(serverName, request.LoginName) Then DropLogin(serverName, request.LoginName)
                Catch cleanupError As Exception
                    log?.Invoke("Warning: could not drop login " & request.LoginName & " during rollback - " & cleanupError.Message)
                End Try
                Throw
            End Try
        End Sub

        ''' <summary>
        ''' Drops the database, closing any open sessions first - without SINGLE_USER the
        ''' drop fails whenever anything is still connected.
        ''' </summary>
        Public Shared Sub DropDatabase(serverName As String, databaseName As String, loginToDrop As String, log As Action(Of String))
            Dim nameError = ValidateIdentifier(databaseName, "database name")
            If nameError IsNot Nothing Then Throw New ArgumentException(nameError)

            ExecuteNonQuery(serverName, "master",
                "ALTER DATABASE " & Bracket(databaseName) & " SET SINGLE_USER WITH ROLLBACK IMMEDIATE")
            ExecuteNonQuery(serverName, "master", "DROP DATABASE " & Bracket(databaseName))
            log?.Invoke("Dropped database " & databaseName & ".")

            If String.IsNullOrEmpty(loginToDrop) Then Return
            DropLogin(serverName, loginToDrop)
            log?.Invoke("Dropped SQL login " & loginToDrop & ".")
        End Sub

        Public Shared Sub DropLogin(serverName As String, loginName As String)
            Dim nameError = ValidateIdentifier(loginName, "login name")
            If nameError IsNot Nothing Then Throw New ArgumentException(nameError)
            ExecuteNonQuery(serverName, "master", "DROP LOGIN " & Bracket(loginName))
        End Sub

        Public Shared Sub ResetLoginPassword(serverName As String, loginName As String, password As String)
            Dim nameError = ValidateIdentifier(loginName, "login name")
            If nameError IsNot Nothing Then Throw New ArgumentException(nameError)
            If String.IsNullOrEmpty(password) Then Throw New ArgumentException("Enter a password.")

            ExecuteNonQuery(serverName, "master",
                "ALTER LOGIN " & Bracket(loginName) & " WITH PASSWORD = " & Literal(password))
        End Sub

#End Region

#Region "Helpers"

        Public Shared Function ValidateIdentifier(value As String, what As String) As String
            If String.IsNullOrWhiteSpace(value) Then Return "Enter a " & what & "."
            If Not IdentifierPattern.IsMatch(value) Then
                Return "The " & what & " must start with a letter or underscore and use only letters, digits and underscores (max 63)."
            End If
            Return Nothing
        End Function

        ''' <summary>Connection string an application would use with the created login.</summary>
        Public Shared Function BuildApplicationConnectionString(serverName As String, databaseName As String, loginName As String, password As String) As String
            Return "Server=" & serverName & ";Database=" & databaseName &
                   ";User Id=" & loginName & ";Password=" & password & ";TrustServerCertificate=True"
        End Function

        Private Shared Function Connect(serverName As String, databaseName As String) As SqlConnection
            Dim builder As New SqlConnectionStringBuilder() With {
                .DataSource = serverName,
                .InitialCatalog = databaseName,
                .IntegratedSecurity = True,
                .ConnectTimeout = 5,
                .ApplicationName = "FTP Account Manager"
            }

            Dim connection As New SqlConnection(builder.ConnectionString)
            connection.Open()
            Return connection
        End Function

        Private Shared Sub ExecuteNonQuery(serverName As String, databaseName As String, sql As String)
            Using connection = Connect(serverName, databaseName)
                Using command As New SqlCommand(sql, connection)
                    command.CommandTimeout = CommandTimeoutSeconds
                    command.ExecuteNonQuery()
                End Using
            End Using
        End Sub

        Private Shared Function ExecuteScalar(serverName As String, databaseName As String, sql As String) As Object
            Using connection = Connect(serverName, databaseName)
                Using command As New SqlCommand(sql, connection)
                    command.CommandTimeout = CommandTimeoutSeconds
                    Return command.ExecuteScalar()
                End Using
            End Using
        End Function

        Private Shared Function ReadNullableString(reader As IDataRecord, index As Integer) As String
            If reader.IsDBNull(index) Then Return String.Empty
            Return reader.GetString(index)
        End Function

        ''' <summary>Quotes an identifier the way QUOTENAME does.</summary>
        Private Shared Function Bracket(identifier As String) As String
            Return "[" & identifier.Replace("]", "]]") & "]"
        End Function

        Private Shared Function Literal(value As String) As String
            Return "N'" & value.Replace("'", "''") & "'"
        End Function

#End Region

    End Class

End Namespace
