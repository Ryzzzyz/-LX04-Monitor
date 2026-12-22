$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$bin=Join-Path $env:JAVA_HOME 'bin'
New-Item -ItemType Directory -Force -Path classes | Out-Null
$jar='android-8.1.0\android.jar'
function Confirm-PanelBuild { if($LASTEXITCODE -ne 0){throw "build failed: $LASTEXITCODE"} }
& "$bin\java.exe" -jar ecj.jar -1.8 -proc:none -encoding UTF-8 -bootclasspath $jar -d classes Panel.java
Confirm-PanelBuild
$files=Get-ChildItem -Path classes -Recurse -Filter *.class
& "$bin\java.exe" -cp android-13\lib\d8.jar com.android.tools.r8.D8 --min-api 26 --lib $jar --output . $files.FullName
Confirm-PanelBuild
& .\android-13\aapt.exe package -f -M AndroidManifest.xml -I $jar -F raw.apk
Confirm-PanelBuild
& .\android-13\aapt.exe add raw.apk classes.dex
Confirm-PanelBuild
& .\android-13\zipalign.exe -f 4 raw.apk aligned.apk
Confirm-PanelBuild
if(!(Test-Path local.p12)){
 $env:LX04_SIGN=[guid]::NewGuid().ToString('N')
 Set-Content -Path local.pass -Value $env:LX04_SIGN -Encoding ascii
 & "$bin\keytool.exe" -genkeypair -keystore local.p12 -storepass:env LX04_SIGN -keyalg RSA -keysize 2048 -alias panel -validity 10000 -dname "CN=LX04 Local Monitor"
 Confirm-PanelBuild
}
& "$bin\java.exe" -jar android-13\lib\apksigner.jar sign --ks local.p12 --ks-pass file:local.pass --out LX04-Monitor.apk aligned.apk
Confirm-PanelBuild
& "$bin\java.exe" -jar android-13\lib\apksigner.jar verify --verbose LX04-Monitor.apk
Confirm-PanelBuild
& .\android-13\aapt.exe dump permissions LX04-Monitor.apk