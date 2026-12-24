Imports System.Text

Public Enum Gender
    Masculine
    Feminine
    Neuter
End Enum

Public Enum Inflection
    Nominative
    Accusative
    Genitive
End Enum

''' <summary>Numbers as Greek words, in the gender and case that the sentence needs.</summary>
Public Module Numbers
    Private ReadOnly Units As String() = {"μηδέν", "ένα", "δύο", "τρία", "τέσσερα", "πέντε", "έξι", "επτά", "οκτώ", "εννέα", "δέκα", "έντεκα", "δώδεκα", "δεκατρία", "δεκατέσσερα", "δεκαπέντε", "δεκαέξι", "δεκαεπτά", "δεκαοκτώ", "δεκαεννέα"}
    Private ReadOnly Tens As String() = {"", "", "είκοσι", "τριάντα", "σαράντα", "πενήντα", "εξήντα", "εβδομήντα", "ογδόντα", "ενενήντα"}
    Private ReadOnly Hundreds As String() = {"", "", "διακόσι", "τριακόσι", "τετρακόσι", "πεντακόσι", "εξακόσι", "επτακόσι", "οκτακόσι", "εννιακόσι"}

    Private Function Unit(n As Integer, g As Gender, f As Inflection) As String
        Select Case n
            Case 1
                If g = Gender.Feminine Then Return If(f = Inflection.Genitive, "μίας", "μία")
                If f = Inflection.Genitive Then Return "ενός"
                If g = Gender.Neuter Then Return "ένα"
                Return If(f = Inflection.Accusative, "έναν", "ένας")
            Case 3 : Return If(f = Inflection.Genitive, "τριών", If(g = Gender.Neuter, "τρία", "τρεις"))
            Case 4 : Return If(f = Inflection.Genitive, "τεσσάρων", If(g = Gender.Neuter, "τέσσερα", "τέσσερις"))
            Case 13 : Return If(f = Inflection.Genitive, "δεκατριών", If(g = Gender.Neuter, "δεκατρία", "δεκατρείς"))
            Case 14 : Return If(f = Inflection.Genitive, "δεκατεσσάρων", If(g = Gender.Neuter, "δεκατέσσερα", "δεκατέσσερις"))
        End Select
        Return Units(n)
    End Function

    Private Function Ending(g As Gender, f As Inflection) As String
        If f = Inflection.Genitive Then Return "ων"
        If g = Gender.Feminine Then Return "ες"
        If g = Gender.Neuter Then Return "α"
        Return If(f = Inflection.Accusative, "ους", "οι")
    End Function

    Private Function Below1000(n As Integer, g As Gender, f As Inflection) As String
        Dim parts As New List(Of String)
        Dim h = n \ 100, r = n Mod 100
        If h = 1 Then parts.Add(If(r = 0, "εκατό", "εκατόν"))
        If h > 1 Then parts.Add(If(f = Inflection.Genitive, Hundreds(h).Replace("ό", "ο") & "ων", Hundreds(h) & Ending(g, f)).Replace("σιων", "σίων"))
        If r >= 20 Then
            parts.Add(Tens(r \ 10))
            If r Mod 10 > 0 Then parts.Add(Unit(r Mod 10, g, f))
        ElseIf r > 0 Then
            parts.Add(Unit(r, g, f))
        End If
        Return String.Join(" ", parts)
    End Function

    Public Function Cardinal(n As Long, Optional g As Gender = Gender.Neuter, Optional f As Inflection = Inflection.Nominative) As String
        If n < 0 Then Return "μείον " & Cardinal(-n, g, f)
        If n = 0 Then Return Units(0)
        If n >= 1000000000000L Then Return Digits(n.ToString())
        Dim parts As New List(Of String)
        Dim bill = CInt(n \ 1000000000L), mill = CInt(n \ 1000000L Mod 1000), th = CInt(n \ 1000L Mod 1000), r = CInt(n Mod 1000)
        If bill > 0 Then parts.Add(Below1000(bill, Gender.Neuter, f) & If(bill = 1, If(f = Inflection.Genitive, " δισεκατομμυρίου", " δισεκατομμύριο"), If(f = Inflection.Genitive, " δισεκατομμυρίων", " δισεκατομμύρια")))
        If mill > 0 Then parts.Add(Below1000(mill, Gender.Neuter, f) & If(mill = 1, If(f = Inflection.Genitive, " εκατομμυρίου", " εκατομμύριο"), If(f = Inflection.Genitive, " εκατομμυρίων", " εκατομμύρια")))
        If th = 1 Then
            parts.Add(If(f = Inflection.Genitive, "χιλίων", "χίλι" & Ending(g, f)))
        ElseIf th > 1 Then
            parts.Add(Below1000(th, Gender.Feminine, f) & If(f = Inflection.Genitive, " χιλιάδων", " χιλιάδες"))
        End If
        If r > 0 Then parts.Add(Below1000(r, g, f))
        Return String.Join(" ", parts)
    End Function

    Public Function Digits(text As String) As String
        Return String.Join(" ", text.Where(Function(c) c >= "0"c AndAlso c <= "9"c).Select(Function(c) Units(AscW(c) - 48)))
    End Function

    ''' <summary>The digits after the decimal comma: "05" is "zero five", "25" is "twenty-five".</summary>
    Public Function Fraction(text As String) As String
        If text.StartsWith("0"c) OrElse text.Length > 3 Then Return Digits(text)
        Return Cardinal(Long.Parse(text))
    End Function

    ' stems up to the ending; the second list takes its accent on the ending
    Private ReadOnly OrdUnits As String() = {"", "πρώτ", "δεύτερ", "τρίτ", "τέταρτ", "πέμπτ", "έκτ", "έβδομ", "όγδο", "ένατ", "δέκατ", "ενδέκατ", "δωδέκατ"}
    Private ReadOnly OrdTens As String() = {"", "δέκατ", "εικοστ", "τριακοστ", "τεσσαρακοστ", "πεντηκοστ", "εξηκοστ", "εβδομηκοστ", "ογδοηκοστ", "ενενηκοστ"}
    Private ReadOnly OrdHundreds As String() = {"", "εκατοστ", "διακοσιοστ", "τριακοσιοστ", "τετρακοσιοστ", "πεντακοσιοστ", "εξακοσιοστ", "επτακοσιοστ", "οκτακοσιοστ", "εννιακοσιοστ"}
    Private ReadOnly Plain As String() = {"ος", "ου", "ον", "ο", "οι", "ους", "ων", "η", "ης", "ην", "ες", "α"}
    Private ReadOnly Stressed As String() = {"ός", "ού", "όν", "ό", "οί", "ούς", "ών", "ή", "ής", "ήν", "ές", "ά"}

    ''' <summary>"δέκατος ένατος", "εικοστού", … or Nothing when the ending is not one of an adjective.</summary>
    Public Function Ordinal(n As Integer, ending As String) As String
        Dim i = Array.IndexOf(Plain, StripAccents(ending))
        If i < 0 OrElse n < 1 OrElse n > 1000 Then Return Nothing
        Dim e = Plain(i), s = Stressed(i)
        If n = 1000 Then Return "χιλιοστ" & s
        Dim parts As New List(Of String)
        If n >= 100 Then parts.Add(OrdHundreds(n \ 100) & s)
        Dim r = n Mod 100
        If r > 0 AndAlso r <= 12 Then
            parts.Add(OrdUnits(r) & e)
        ElseIf r > 12 Then
            parts.Add(OrdTens(r \ 10) & If(r < 20, e, s))
            If r Mod 10 > 0 Then parts.Add(OrdUnits(r Mod 10) & e)
        End If
        Return String.Join(" ", parts)
    End Function

    Public Function StripAccents(text As String) As String
        Dim sb As New StringBuilder
        For Each c In text.Normalize(NormalizationForm.FormD)
            If Globalization.CharUnicodeInfo.GetUnicodeCategory(c) <> Globalization.UnicodeCategory.NonSpacingMark Then sb.Append(c)
        Next
        Return sb.ToString().Normalize(NormalizationForm.FormC)
    End Function

    ''' <summary>Value of a Roman numeral, or 0. Greek capitals that look the same are accepted.</summary>
    Public Function Roman(text As String) As Integer
        Dim t = text.Replace("Ι"c, "I"c).Replace("Χ"c, "X"c).Replace("Μ"c, "M"c).Replace("С"c, "C"c)
        If Not RegularExpressions.Regex.IsMatch(t, "^M{0,3}(CM|CD|D?C{0,3})(XC|XL|L?X{0,3})(IX|IV|V?I{0,3})$") OrElse t = "" Then Return 0
        Dim v = 0, last = 0
        For i = t.Length - 1 To 0 Step -1
            Dim x = {1, 5, 10, 50, 100, 500, 1000}("IVXLCDM".IndexOf(t(i)))
            v += If(x < last, -x, x)
            last = Math.Max(last, x)
        Next
        Return v
    End Function

    ''' <summary>Value of a Greek letter numeral (ΙΒ = 12), or 0.</summary>
    Public Function Letters(text As String) As Integer
        Dim t = text.Replace("ΣΤ", "Ϛ").Replace("Στ", "Ϛ").Replace("στ", "Ϛ").ToUpperInvariant()
        Dim ones = "ΑΒΓΔΕϚΖΗΘ", decades = "ΙΚΛΜΝΞΟΠ"
        If t.Length = 1 Then
            Dim a = ones.IndexOf(t(0)), b = decades.IndexOf(t(0))
            Return If(a >= 0, a + 1, If(b >= 0, (b + 1) * 10, 0))
        End If
        If t.Length = 2 AndAlso decades.IndexOf(t(0)) >= 0 AndAlso ones.IndexOf(t(1)) >= 0 Then Return (decades.IndexOf(t(0)) + 1) * 10 + ones.IndexOf(t(1)) + 1
        Return 0
    End Function
End Module
