' Kovan'i baslatir ve izler (konsol penceresi gorunmez).
' bin\Kovan.exe yoksa ya da src\ icindeki kod ondan yeniyse once build.ps1 ile derler (Windows'ta hazir .NET Framework derleyicisi).
' Kovan beklenmedik sekilde kapanirsa (cikis kodu 0 degilse) birkac saniye sonra yeniden baslatir.
' "Kovan'dan cik", "Yeniden baslat" ve ikinci kopya (zaten aciksa) cikis kodu 0 ile biter; o zaman izleme de biter.
' Arka arkaya cok sik coker ise (2 dakikada 5 kez) dongu durur, boylece surekli acilip kapanmaz.
Set fso = CreateObject("Scripting.FileSystemObject")
Set sh = CreateObject("WScript.Shell")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
exe = dir & "\bin\Kovan.exe"

Function Newer(folder, t)
  Newer = False
  Dim f, s
  For Each f In folder.Files
    If f.DateLastModified > t Then Newer = True : Exit Function
  Next
  For Each s In folder.SubFolders
    If Newer(s, t) Then Newer = True : Exit Function
  Next
End Function

build = Not fso.FileExists(exe)
If Not build And fso.FolderExists(dir & "\src") Then build = Newer(fso.GetFolder(dir & "\src"), fso.GetFile(exe).DateLastModified)
If build Then sh.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File """ & dir & "\build.ps1""", 0, True
If Not fso.FileExists(exe) Then
  MsgBox "Kovan derlenemedi. Ayrintilar icin klasorde PowerShell ile su komutu calistirin:" & vbCrLf & vbCrLf & "powershell -ExecutionPolicy Bypass -File build.ps1", 16, "Kovan"
  WScript.Quit 1
End If

restarts = 0
windowStart = Now
Do
  rc = sh.Run("""" & exe & """", 1, True)
  If rc = 0 Then Exit Do
  If DateDiff("s", windowStart, Now) > 120 Then
    windowStart = Now
    restarts = 0
  End If
  restarts = restarts + 1
  If restarts > 5 Then Exit Do
  WScript.Sleep 3000
Loop