Imports System.Linq
Imports Microsoft.Web.Administration

Namespace Core

    ''' <summary>Where one physical folder is wired into IIS.</summary>
    Public NotInheritable Class IisPathUsage
        Public Property SiteName As String
        Public Property VirtualPath As String
        Public Property PhysicalPath As String
        Public Property IsSiteRoot As Boolean
        Public Property Protocols As String

        Public ReadOnly Property Describe As String
            Get
                If IsSiteRoot Then Return "the content root of site '" & SiteName & "'"
                Return "'" & VirtualPath & "' on site '" & SiteName & "'"
            End Get
        End Property
    End Class

    ''' <summary>
    ''' Every physical folder IIS refers to, across all sites, applications and virtual
    ''' directories, in a single ServerManager pass. Used to work out whether a folder is
    ''' safe to delete.
    ''' </summary>
    Public NotInheritable Class IisInventory

        Private Sub New()
        End Sub

        Public Shared Function ListPathUsage() As List(Of IisPathUsage)
            Dim usage As New List(Of IisPathUsage)()

            Using manager As New ServerManager()
                For Each site As Site In manager.Sites
                    Dim protocols = String.Join("/", site.Bindings.
                        Select(Function(b) b.Protocol).
                        Distinct(StringComparer.OrdinalIgnoreCase))

                    For Each app As Microsoft.Web.Administration.Application In site.Applications
                        For Each vdir As VirtualDirectory In app.VirtualDirectories
                            Dim appPath = If(app.Path = "/", String.Empty, app.Path)
                            Dim vdirPath = If(vdir.Path = "/", String.Empty, vdir.Path)
                            Dim combined = appPath & vdirPath
                            If combined.Length = 0 Then combined = "/"

                            usage.Add(New IisPathUsage With {
                                .SiteName = site.Name,
                                .VirtualPath = combined,
                                .PhysicalPath = vdir.PhysicalPath,
                                .IsSiteRoot = (app.Path = "/" AndAlso vdir.Path = "/"),
                                .Protocols = protocols
                            })
                        Next
                    Next
                Next
            End Using

            Return usage
        End Function

    End Class

End Namespace
