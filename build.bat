@echo off
setlocal enabledelayedexpansion

set "SKIP_BRIDGE=false"
set "MEWGENICS_MODS_FOLDER=not found"
set "MEWGENICS_GAME_DIR=not found"
set "ISCC_EXE=C:\Program Files\Inno Setup 7\ISCC.exe"
rem Run from the directory containing this .bat file
cd /d "%~dp0"


rem Check for Mewgenics folder override file
set "OVERRIDE_FILE=%~dp0build.bat Mewgenics Folder override.txt"
if exist "%OVERRIDE_FILE%" (
    set /p "OVERRIDE_PATH=" < "%OVERRIDE_FILE%"
    if defined OVERRIDE_PATH (
        if exist "!OVERRIDE_PATH!\Mewgenics.exe" (
            set "MEWGENICS_GAME_DIR=!OVERRIDE_PATH!"
            echo Using override Mewgenics folder: !MEWGENICS_GAME_DIR!
            goto mod_folder_autodetect
        ) else (
            echo Override path does not contain Mewgenics.exe: !OVERRIDE_PATH!
        )
    )
)

:game_folder_autodetect

rem Auto-detect the Mewgenics installation via Steam registry + libraryfolders.vdf.
for /F "tokens=2,*" %%A in ('reg query "HKCU\Software\Valve\Steam" /v SteamPath 2^>NUL') do (
    set "STEAM_PATH=%%B"
)
if not defined STEAM_PATH (
    echo [ERROR] Steam not found in registry.
    pause
    exit /b 1
)
set "STEAM_PATH=!STEAM_PATH:/=\!"
echo [INFO] Steam path: !STEAM_PATH!
rem libraryfolders.vdf lists all Steam library folders
set "LF=%STEAM_PATH%\steamapps\libraryfolders.vdf"
if exist "%LF%" (
    for /F "usebackq delims=" %%A in (`findstr /R /C:"path" "%LF%" 2^>NUL`) do (
        set "LINE=%%A"
        for %%B in (!LINE!) do set "LAST=%%B"
        set "LAST=!LAST:"=!"
        set "LAST=!LAST:\\=\!"
        set "MANIFEST=!LAST!\steamapps\appmanifest_686060.acf"
        if exist "!MANIFEST!" (
            for /F "usebackq delims=" %%M in (`findstr /R /C:"installdir" "!MANIFEST!" 2^>NUL`) do (
                for %%B in (%%M) do set "ID=%%B"
                set "ID=!ID:"=!"
                set "GAME_CAND=!LAST!\steamapps\common\!ID!"
                if exist "!GAME_CAND!\Mewgenics.exe" (
                    set "MEWGENICS_GAME_DIR=!GAME_CAND!"
                )
            )
        )
    )
)

:mod_folder_autodetect

rem Resolve the mods folder: <game>\mods if present, otherwise <game>\Mewtator\mods.
if not "!MEWGENICS_GAME_DIR!" == "not found" (
    if exist "!MEWGENICS_GAME_DIR!\mods" (
        set "MEWGENICS_MODS_FOLDER=!MEWGENICS_GAME_DIR!\mods"
    ) else (
        set "MEWGENICS_MODS_FOLDER=!MEWGENICS_GAME_DIR!\Mewtator\mods"
    )
)

echo Detected Mewgenics folder: !MEWGENICS_GAME_DIR!
echo Detected Mewgenics mod folder: !MEWGENICS_MODS_FOLDER!


:parse_args
:: If there are no more arguments, stop looping
if "%~1"=="" goto end_parse

if /i "%~1"=="--skip-bridge" (
    set "SKIP_BRIDGE=true"

) else if /i "%~1"=="--dev" (
    set "DEVMODE=true"

) else if /i "%~1"=="--include-installer" (
    set "INCLUDE_INSTALLER=true"

) else (
    echo Unknown option: %1
)
:: Move to the next argument and repeat
shift
goto parse_args

:end_parse

if "%DEVMODE%"=="true" (
    rem Force kill any processes of Mewgenics.exe if there are any
    tasklist /FI "IMAGENAME eq Mewgenics.exe" 2>NUL | %windir%\System32\find.exe /I "Mewgenics.exe" >NUL
    if %ERRORLEVEL% EQU 0 (
        echo Killing Mewgenics.exe processes...
        taskkill /IM Mewgenics.exe /F >NUL 2>&1
    ) else (
        echo No Mewgenics.exe processes found.
    )

    @REM wait one second:
    %windir%\System32\timeout.exe /T 1 /NOBREAK >NUL

    @REM If mewgenics still open try to kill x64dbg.exe if there are any:
    tasklist /FI "IMAGENAME eq Mewgenics.exe" 2>NUL | %windir%\System32\find.exe /I "Mewgenics.exe" >NUL
    if %ERRORLEVEL% EQU 0 (
        echo Mewgenics.exe is still running.
        tasklist /FI "IMAGENAME eq x64dbg.exe" 2>NUL | %windir%\System32\find.exe /I "x64dbg.exe" >NUL
        if %ERRORLEVEL% EQU 0 (
            echo Killing x64dbg.exe processes...
            taskkill /IM x64dbg.exe /F >NUL 2>&1
        ) else (
            echo No x64dbg.exe processes found.
        )
        %windir%\System32\timeout.exe /T 1 /NOBREAK >NUL
    ) else (
        echo Mewgenics.exe is not running.
    )
)

rem python exclude.py
rem python find_dangerous_hooks.py
rem python gen_hooks.py

rem Remove obj and bin folders
if exist "obj" rmdir /S /Q "obj"
if exist "bin" rmdir /S /Q "bin"

if "!INCLUDE_INSTALLER!"=="true" (
    rem Create installer/mod staging folder if missing
    if not exist "installer\mod" mkdir "installer\mod"
    if not exist "installer\mod\the_spreadsheet_edmund_hates" mkdir "installer\mod\the_spreadsheet_edmund_hates"
    if not exist "installer\mod\the_spreadsheet_edmund_hates\swfs" mkdir "installer\mod\the_spreadsheet_edmund_hates\swfs"
)

if "%SKIP_BRIDGE%"=="false" (
    setlocal
    set "VSWHERE=C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe"
    rem Find the latest Visual Studio installation containing the x64 C++ tools

    if not exist "!VSWHERE!" (
        echo ERROR: vswhere.exe was not found:
        echo   "!VSWHERE!"
        exit /B 1
    )

    for /F "usebackq delims=" %%I in (`"!VSWHERE!" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do (
        set "VS_PATH=%%I"
    )

    if not defined VS_PATH (
        echo ERROR: Visual Studio with the required C++ tools was not found.
        exit /B 1
    )

    set "VCVARS=!VS_PATH!\VC\Auxiliary\Build\vcvars64.bat"

    if not exist "!VCVARS!" (
        echo ERROR: vcvars64.bat was not found:
        echo   "!VCVARS!"
        exit /B 1
    )

    rem Load the Visual Studio x64 build environment and compile the DLL
    call "!VCVARS!" || exit /B 1

    cl /LD /O2 /EHsc "MewjectorBridge.cpp" /Fe:"MewjectorBridge.dll"
    if errorlevel 1 exit /B 1

    rem Remove intermediate compiler files
    if exist "MewjectorBridge.exp" del /Q "MewjectorBridge.exp"
    if exist "MewjectorBridge.lib" del /Q "MewjectorBridge.lib"
    if exist "MewjectorBridge.obj" del /Q "MewjectorBridge.obj"

    endlocal
) else (
    echo Skipping MewjectorBridge build as per SKIP_BRIDGE flag.
)

if "!INCLUDE_INSTALLER!"=="true" (
    rem Copy MewjectorBridge.dll to the installer
    copy /Y "MewjectorBridge.dll" "installer\mod\the_spreadsheet_edmund_hates\MewjectorBridge.dll" >NUL
    if errorlevel 1 exit /B 1
    echo Copied MewjectorBridge.dll to installer\mod\the_spreadsheet_edmund_hates\MewjectorBridge.dll
)

rem Publish the .NET mod
dotnet publish -c Release -r win-x64 --self-contained

rem print error:
if errorlevel 1 (
    echo Error occurred during dotnet publish -c Release -r win-x64 --self-contained
    pause
    exit /B 1
)

if "!INCLUDE_INSTALLER!"=="true" (
    rem Copy the .NET mod to the installer
    copy /Y "bin\Release\net8.0-windows\win-x64\publish\the_spreadsheet_edmund_hates.dll" "installer\mod\the_spreadsheet_edmund_hates\the_spreadsheet_edmund_hates.dll" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of the .NET mod to the installer.
        pause
        exit /B 1
    )
    echo Copied the_spreadsheet_edmund_hates.dll to installer\mod\the_spreadsheet_edmund_hates\the_spreadsheet_edmund_hates.dll

    copy /Y "description.json" "installer\mod\the_spreadsheet_edmund_hates\description.json" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of description.json.
        pause
        exit /B 1
    )
    echo Copied description.json to installer\mod\the_spreadsheet_edmund_hates\description.json

    rem Copy SWF files to the installer
    copy /Y "swf\house_table_stats.swf" "installer\mod\the_spreadsheet_edmund_hates\swfs\house_table_stats.swf" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of house_table_stats.swf.
        pause
        exit /B 1
    )
    echo Copied house_table_stats.swf to installer\mod\the_spreadsheet_edmund_hates\swfs\house_table_stats.swf

    copy /Y "swf\swflist.gon.append" "installer\mod\the_spreadsheet_edmund_hates\swfs\swflist.gon.append" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of swflist.gon.append.
        pause
        exit /B 1
    )
    echo Copied swflist.gon.append to installer\mod\the_spreadsheet_edmund_hates\swfs\swflist.gon.append

    @REM wait 1 second or we get "The process cannot access the file because it is being used by another process"
    %windir%\System32\timeout.exe /T 1 /NOBREAK >NUL

    echo Compiling installer...
    if not exist "!ISCC_EXE!" (
        echo ERROR: Inno Setup compiler ISCC.exe was not found:
        echo   "!ISCC_EXE!"
        pause
        exit /B 1
    )
    if errorlevel 1 (
        echo Error occurred during installer build.
        pause
        exit /B 1
    )
)

if not "!MEWGENICS_GAME_DIR!" == "not found" (
        
    rem Copy the .NET mod to the live Mewgenics installation while live debugging
    rem DLL goes to the mod's subfolder.
    if not exist "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates" mkdir "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates"
    copy /Y "bin\Release\net8.0-windows\win-x64\publish\the_spreadsheet_edmund_hates.dll" "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\the_spreadsheet_edmund_hates.dll" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of the dll file to the live Mewgenics installation. Maybe the mod folder doesn't exist already?
        pause
        exit /B 1
    )
    echo Copied the_spreadsheet_edmund_hates.dll to !MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\the_spreadsheet_edmund_hates.dll

    rem Copy SWF files to the live install (assets stay inside the mod subfolder)
    if not exist "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\swfs" mkdir "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\swfs"
    copy /Y "swf\house_table_stats.swf" "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\swfs\house_table_stats.swf" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of house_table_stats.swf.
        pause
        exit /B 1
    )
    echo Copied house_table_stats.swf to !MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\swfs\house_table_stats.swf

    copy /Y "swf\swflist.gon.append" "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\swfs\swflist.gon.append" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of swflist.gon.append.
        pause
        exit /B 1
    )
    echo Copied swflist.gon.append to !MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\swfs\swflist.gon.append

    rem Copy the MewjectorBridge to the live Mewgenics installation (mod subfolder)
    copy /Y "MewjectorBridge.dll" "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\MewjectorBridge.dll" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of the bridge dll to the live Mewgenics installation.
        pause
        exit /B 1
    )
    echo Copied MewjectorBridge.dll to !MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\MewjectorBridge.dll

    rem Copy description.json metadata for the mod manager
    copy /Y "description.json" "!MEWGENICS_MODS_FOLDER!\the_spreadsheet_edmund_hates\description.json" >NUL
    if errorlevel 1 (
        echo Error occurred during copy of description.json.
        pause
        exit /B 1
    )

    if "%DEVMODE%"=="true" (
        rem Example save-file copies:
        rem copy /Y "%APPDATA%\Glaiel Games\Mewgenics\76561198041742179\saves\steamcampaign01 - Copy.sav" "%APPDATA%\Glaiel Games\Mewgenics\76561198041742179\saves\steamcampaign01.sav" >NUL
        rem if errorlevel 1 exit /B 1
        rem copy /Y "%APPDATA%\Glaiel Games\Mewgenics\76561198041742179\saves\steamcampaign02 - Copy.sav" "%APPDATA%\Glaiel Games\Mewgenics\76561198041742179\saves\steamcampaign02.sav"

        rem Wait one second to ensure memory is freed up
        C:\Windows\System32\timeout.exe /T 1 /NOBREAK >NUL
        "!MEWGENICS_GAME_DIR!\Mewgenics.exe"
    )
)

echo.
echo Build completed successfully.
pause
exit /B 0
