Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports System.Threading
Imports System.Threading.Tasks

Public Enum JobState
    Added
    Opening
    Ready
    Waiting
    Working
    Done
    Failed
End Enum

''' <summary>A book in the list.</summary>
Public Class Job
    Public Property Files As New List(Of String)
    ''' <summary>Own settings of this book, or Nothing for the common ones.</summary>
    Public Property Options As MakeOptions
    Public Property State As JobState
    Public Property Output As New List(Of String)
    Public Property Message As String = ""
    <JsonIgnore> Public Property Tried As Boolean
    <JsonIgnore> Public Property Book As Book
    <JsonIgnore> Public Property Fraction As Double
    <JsonIgnore> Public Property Left As Double = -1
    <JsonIgnore> Public Property Detail As String = ""

    Public Function Name() As String
        If Book IsNot Nothing AndAlso Book.Title <> "" Then Return Book.Title
        If Files.Count > 1 Then Return Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(Files(0))))
        Return If(Files.Count = 0, "", Path.GetFileNameWithoutExtension(Files(0)))
    End Function

    ''' <summary>Changes when the file changes, so an old reading is never used for a new version of the book.</summary>
    Public Function Folder() As String
        Dim sb As New StringBuilder
        For Each f In Files
            Dim i As New FileInfo(f)
            sb.Append(Path.GetFullPath(f).ToLowerInvariant()).Append("|"c)
            If i.Exists Then sb.Append(i.Length).Append("|"c).Append(i.LastWriteTimeUtc.Ticks)
            sb.Append(";"c)
        Next
        Return Path.Combine(Paths.Work, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).Substring(0, 16).ToLowerInvariant())
    End Function

    Private Function BookFile() As String
        Return Path.Combine(Folder(), "book.json")
    End Function

    ''' <summary>Opens the book, or the copy with the user's changes from last time.</summary>
    Public Sub Open(opt As ReadOptions, again As Boolean, ct As CancellationToken)
        Dim f = BookFile()
        If Not again AndAlso File.Exists(f) Then
            Try
                Book = JsonSerializer.Deserialize(Of Book)(File.ReadAllText(f))
                If Book IsNot Nothing AndAlso Book.Chapters.Count > 0 Then Return
            Catch ex As JsonException
                Log.Write("The saved copy of a book could not be read", ex)
            End Try
        End If
        Book = Reader.Open(Files, opt, ct)
        SaveBook()
    End Sub

    Public Sub SaveBook()
        If Book Is Nothing Then Return
        Directory.CreateDirectory(Folder())
        JsonFile.Save(BookFile(), Book)
    End Sub
End Class

Public Module JobList
    Private Function FileName() As String
        Return Path.Combine(Paths.BaseDir, "queue.json")
    End Function

    Public Function Load() As List(Of Job)
        Try
            If File.Exists(FileName()) Then
                Dim l = JsonSerializer.Deserialize(Of List(Of Job))(File.ReadAllText(FileName()))
                If l IsNot Nothing Then
                    For Each j In l
                        If j.State <> JobState.Done AndAlso j.State <> JobState.Failed Then j.State = JobState.Added
                        j.Options?.Fix()
                    Next
                    Return l.Where(Function(j) j.Files.Count > 0 AndAlso File.Exists(j.Files(0))).ToList()
                End If
            End If
        Catch ex As Exception
            Log.Write("The list of books could not be read", ex)
        End Try
        Return New List(Of Job)
    End Function

    Public Sub Save(jobs As IEnumerable(Of Job))
        Try
            JsonFile.Save(FileName(), jobs.ToList())
        Catch ex As Exception
            Log.Write("The list of books could not be saved", ex)
        End Try
    End Sub

    ''' <summary>
    ''' Files and folders to books. A folder with only pictures is one scanned book; pictures dropped together are one book too.
    ''' </summary>
    Public Function Collect(names As IEnumerable(Of String), ByRef unknown As Integer) As List(Of List(Of String))
        Dim res As New List(Of List(Of String)), loose As New List(Of String)
        For Each n In names
            If Directory.Exists(n) Then
                Dim here = Directory.EnumerateFiles(n, "*", New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True}).Where(Function(f) Reader.IsSupported(f)).ToList()
                For Each g In here.GroupBy(Function(f) Path.GetDirectoryName(f)).OrderBy(Function(x) x.Key, StringComparer.CurrentCultureIgnoreCase)
                    Dim books = g.Where(Function(f) Not Reader.IsPicture(f)).ToList(), pics = g.Where(Function(f) Reader.IsPicture(f)).ToList()
                    For Each b In Natural(books) : res.Add(New List(Of String) From {b}) : Next
                    ' next to a real book, pictures are covers
                    If books.Count = 0 AndAlso pics.Count > 0 Then res.Add(Natural(pics))
                Next
            ElseIf File.Exists(n) AndAlso Reader.IsPicture(n) Then
                loose.Add(n)
            ElseIf File.Exists(n) AndAlso Reader.IsSupported(n) Then
                res.Add(New List(Of String) From {n})
            Else
                unknown += 1
            End If
        Next
        If loose.Count > 0 Then res.Add(Natural(loose))
        Return res
    End Function

    ''' <summary>"page 2" before "page 10".</summary>
    Public Function Natural(files As IEnumerable(Of String)) As List(Of String)
        Return files.OrderBy(Function(f) RegularExpressions.Regex.Replace(Path.GetFileName(f), "\d+", Function(m) m.Value.PadLeft(12, "0"c)), StringComparer.CurrentCultureIgnoreCase).ToList()
    End Function

    ''' <summary>Deletes the unfinished parts of books that were not touched for two weeks.</summary>
    Public Sub CleanUp(keep As IEnumerable(Of Job))
        Try
            Dim used = keep.Select(Function(j) j.Folder()).ToHashSet(StringComparer.OrdinalIgnoreCase)
            For Each d In Directory.GetDirectories(Paths.Work)
                If Not used.Contains(d) AndAlso Directory.GetFiles(d).Select(Function(f) File.GetLastWriteTimeUtc(f)).DefaultIfEmpty(Date.MinValue).Max() < Date.UtcNow.AddDays(-14) Then Directory.Delete(d, True)
            Next
        Catch ex As Exception
            Log.Write("Old parts could not be deleted", ex)
        End Try
    End Sub
End Module
