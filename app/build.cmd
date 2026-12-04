@echo off
rem PZL-EV – budowa PZL-EV.exe (self-contained, single-file, win-x64): restore, testy, publikacja.
rem Wymaga .NET 10 SDK na maszynie budujacej. Na maszynach uzytkownikow .NET NIE jest potrzebny.
setlocal
cd /d "%~dp0"

dotnet --version || (echo Brak .NET SDK - zainstaluj .NET 10 SDK & exit /b 1)

rem eFOSS: nexus.global.lmco.com BEZ proxy (dokumentacja eFOSS, Quick start pkt 4). Gdyby na stanowisku
rem bylo ustawione HTTP_PROXY, wylaczamy je dla domen .lmco.com.
set NO_PROXY=.lmco.com,nexus.global.lmco.com

rem Token eFOSS: lokalny plik eFOSS.local.cmd obok build.cmd (NIE w repozytorium - jest w .gitignore).
rem Tresc pliku (jedna linia):
rem   set NuGetPackageSourceCredentials_eFOSS=Username=^<NTID^>;Password=^<TOKEN^>
if exist "%~dp0eFOSS.local.cmd" call "%~dp0eFOSS.local.cmd"
if not defined NuGetPackageSourceCredentials_eFOSS echo UWAGA: brak tokenu eFOSS - utworz eFOSS.local.cmd ^(README.md^).

rem Ekrany webowe (React + TypeScript, app\web): npm ci, testy, budowa do app\web\dist - wbudowane w PZL-EV.exe
rem (docs\architektura.md, rozdz. 5.4). Wymaga Node.js (LTS) z npm na maszynie budujacej; u uzytkownikow NIE jest potrzebny.
rem Bez npm - uzyty istniejacy app\web\dist (ostrzezenie); bez npm i bez dist - przerwanie.
rem Pakiety npm - jak NuGet - z eFOSS (Nexus), z tym samym NTID i tokenem (NuGetPackageSourceCredentials_eFOSS z
rem eFOSS.local.cmd) i certyfikatem LM (inspekcja TLS). Inny adres rejestru albo plik certyfikatu - w eFOSS.local.cmd:
rem   set EFOSS_NPM_REGISTRY=https://nexus.global.lmco.com/repository/^<repozytorium-npm^>/
rem   set EFOSS_CA_FILE=^<sciezka do pliku .pem^>
if not defined EFOSS_NPM_REGISTRY set "EFOSS_NPM_REGISTRY=https://nexus.global.lmco.com/repository/npm-proxy/"
if not defined EFOSS_CA_FILE set "EFOSS_CA_FILE=C:\LM_CERT\Combined_pem.pem"
if exist "%EFOSS_CA_FILE%" set "NODE_EXTRA_CA_CERTS=%EFOSS_CA_FILE%"
rem Logowanie npm do Nexusa: _auth = base64(NTID:token) - liczone z tej samej zmiennej co dla NuGet; nigdzie nie zapisywane w repo.
set "EFOSS_NPM_AUTH="
if defined NuGetPackageSourceCredentials_eFOSS for /f "usebackq delims=" %%a in (`powershell -NoProfile -Command "if ($env:NuGetPackageSourceCredentials_eFOSS -match 'Username=([^;]+);Password=(.+)$') { [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Matches[1].Trim() + ':' + $Matches[2].Trim())) }"`) do set "EFOSS_NPM_AUTH=%%a"
rem Konfiguracja npm tylko na czas budowy (plik w %TEMP%, usuwany po npm): rejestr eFOSS, logowanie, krotkie ponowienia.
set "EFOSS_NPM_SCOPE=%EFOSS_NPM_REGISTRY:https:=%"
set "PZLEV_NPMRC=%TEMP%\pzl-ev-build.npmrc"

where npm >nul 2>&1
if errorlevel 1 (
  if exist "web\dist\index.html" (
    echo UWAGA: brak Node.js / npm - uzyty istniejacy app\web\dist bez przebudowy.
  ) else (
    echo Brak Node.js / npm i brak app\web\dist - zainstaluj Node.js LTS ^(README.md, "Ekrany webowe"^). & exit /b 1
  )
) else (
  > "%PZLEV_NPMRC%" echo registry=%EFOSS_NPM_REGISTRY%
  if defined EFOSS_NPM_AUTH >> "%PZLEV_NPMRC%" echo %EFOSS_NPM_SCOPE%:_auth=%EFOSS_NPM_AUTH%
  >> "%PZLEV_NPMRC%" echo fetch-retries=1
  >> "%PZLEV_NPMRC%" echo fetch-retry-maxtimeout=15000
  set "npm_config_userconfig=%PZLEV_NPMRC%"
  echo.
  echo [1/4] Ekrany webowe - pobieranie pakietow npm z %EFOSS_NPM_REGISTRY%
  if defined EFOSS_NPM_AUTH (echo       logowanie: NTID i token eFOSS) else (echo       UWAGA: bez tokenu eFOSS - Nexus moze odmowic, 401)
  if defined NODE_EXTRA_CA_CERTS (echo       certyfikat LM: %EFOSS_CA_FILE%) else (echo       UWAGA: brak pliku certyfikatu LM %EFOSS_CA_FILE% - mozliwy blad SELF_SIGNED_CERT_IN_CHAIN)
  pushd web
  call npm ci --no-audit --no-fund || (popd & del "%PZLEV_NPMRC%" >nul 2>&1 & echo. & echo npm ci nieudany. SELF_SIGNED_CERT_IN_CHAIN = brak certyfikatu LM, EFOSS_CA_FILE; E401 = token eFOSS; E404 = zly adres rejestru, EFOSS_NPM_REGISTRY; ETIMEDOUT = siec LM / VPN. Patrz README.md, "Ekrany webowe". & exit /b 1)
  echo [2/4] Ekrany webowe - testy
  call npm test || (popd & del "%PZLEV_NPMRC%" >nul 2>&1 & echo Testy ekranow webowych nie przeszly - publikacja przerwana. & exit /b 1)
  echo [3/4] Ekrany webowe - budowa app\web\dist
  call npm run build || (popd & del "%PZLEV_NPMRC%" >nul 2>&1 & echo Budowa ekranow webowych nieudana. & exit /b 1)
  popd
  del "%PZLEV_NPMRC%" >nul 2>&1
  set "npm_config_userconfig="
)
set "EFOSS_NPM_AUTH="

echo.
echo [4/4] Aplikacja - pakiety NuGet z eFOSS, testy, publikacja PZL-EV.exe
dotnet restore src\PzlEv.csproj -r win-x64 || (
  echo.
  echo Restore nieudany. NU1301 = brak polaczenia z eFOSS ^(siec LM / VPN, proxy w konfiguracji NuGet^),
  echo 401 Unauthorized = brak lub niewazny token eFOSS. Patrz README.md, "Pakiety NuGet w srodowisku LM".
  exit /b 1
)
rem Testy logiki (tests\PzlEv.Tests.csproj). Pakiety xUnit przy pierwszym pobraniu trafiaja w eFOSS do zatwierdzenia -
rem do tego czasu testy sa pomijane z ostrzezeniem; nieudany test przerywa publikacje.
dotnet restore tests\PzlEv.Tests.csproj >nul 2>&1
if errorlevel 1 (
  echo UWAGA: pakiety testow ^(xUnit^) niedostepne w eFOSS - testy pominiete.
) else (
  rem Testy SQL na zdalnej bazie TEST trwaja dlugo - kazdy test zaklada tabele migracjami. Wykonywane tylko
  rem przy "build.cmd sql" albo z jawna zmienna PZLEV_TEST_SQL, np. lokalny SQL Server.
  if /i "%~1"=="sql" (
    echo Testy SQL: baza TEST z pzl-ev.json ^(konto AD^) - moga potrwac kilkadziesiat minut.
  ) else if not defined PZLEV_TEST_SQL (
    set PZLEV_SQL_TESTS=0
    echo Testy SQL pominiete - uruchom "build.cmd sql", aby je wykonac ^(README.md^).
  )
  dotnet test tests\PzlEv.Tests.csproj -c Release --no-restore || (echo Testy nie przeszly - publikacja przerwana. & exit /b 1)
)

dotnet publish src\PzlEv.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -o publish || exit /b 1

echo.
echo Gotowe: %~dp0publish\PZL-EV.exe
echo Skopiuj PZL-EV.exe na dysk sieciowy i uruchom z \\serwer\udzial\... (patrz README.md).
endlocal
