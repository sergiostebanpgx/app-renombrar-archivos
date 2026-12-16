# Crea una carpeta de demostración con archivos de ejemplo y un proceso guardado (.renombrador)
# que incluye casos correctos y casos con error, para probar el programa sin riesgo.
# Uso: powershell -File tools\crear-demo.ps1 [-Destino C:\ruta] [-Cantidad 20]
param(
    [string]$Destino = (Join-Path $env:TEMP 'RenombradorDemo'),
    [int]$Cantidad = 20
)
$ErrorActionPreference = 'Stop'
$carpeta = Join-Path $Destino 'Matriculas'
if (Test-Path $carpeta) { Remove-Item $carpeta -Recurse -Force }
New-Item -ItemType Directory -Path $carpeta -Force | Out-Null

$nombres = 'JUAN PEREZ','ANA GOMEZ','LUIS TORRES','MARIA RUIZ','PEDRO DIAZ','SOFIA LARA','CARLOS VEGA','LAURA MORA','JORGE SOTO','ELENA CANO',
           'DIEGO ROJAS','PAULA NIETO','ANDRES GIL','CLARA RIOS','MARIO LEON','ROSA PAZ','HUGO SAEZ','IRENE MAS','RAUL BLANCO','NURIA PONS'
$originales = @(); $nuevos = @()
for ($i = 1; $i -le $Cantidad; $i++) {
    $orig = 'Documento_{0:D3}.pdf' -f $i
    Set-Content -Path (Join-Path $carpeta $orig) -Value "Contenido del archivo original $orig" -Encoding UTF8
    $originales += $orig
    $nuevos += 'MATRICULA_' + $nombres[($i - 1) % $nombres.Count].Replace(' ', '_')
}
# Otros tipos de archivo y un archivo que ya ocupa un nombre
'Foto_01.jpg', 'Foto_02.jpg', 'Informe.docx', 'Listado.xlsx', 'factura.pdf.pdf' | ForEach-Object { Set-Content -Path (Join-Path $carpeta $_) -Value $_ }
Set-Content -Path (Join-Path $carpeta 'MATRICULA_EXISTENTE.pdf') -Value 'ya existia'

# Casos de error intencionales para la demostración
if ($Cantidad -ge 8) {
    $nuevos[3] = 'MATRICULA_MARIA/RUIZ'        # carácter no permitido
    $nuevos[5] = $nuevos[4]                     # nombre repetido
    $nuevos[7] = 'MATRICULA_EXISTENTE.pdf'      # ya existe en la carpeta
}

$xmlEsc = { param($s) [System.Security.SecurityElement]::Escape($s) }
$perfil = @"
<?xml version="1.0" encoding="utf-8"?>
<ProcesoRenombrado xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
  <FolderPath>$(& $xmlEsc $carpeta)</FolderPath>
  <IncludeSubfolders>false</IncludeSubfolders>
  <Mode>Positional</Mode>
  <OriginalsText>$(& $xmlEsc ($originales -join "`r`n"))</OriginalsText>
  <NewNamesText>$(& $xmlEsc ($nuevos -join "`r`n"))</NewNamesText>
  <Pairs />
  <AutomaticFixExtensions>false</AutomaticFixExtensions>
  <Numbering><BaseName>FACTURA</BaseName><KeepOriginalName>false</KeepOriginalName><Start>1</Start><Step>1</Step><Digits>3</Digits><Separator>_</Separator><Position>After</Position></Numbering>
  <Options><StripDuplicateExtension>true</StripDuplicateExtension><ReplaceInvalidCharacters>false</ReplaceInvalidCharacters><AutoNumberDuplicates>false</AutoNumberDuplicates></Options>
</ProcesoRenombrado>
"@
$rutaPerfil = Join-Path $Destino 'demo.renombrador'
Set-Content -Path $rutaPerfil -Value $perfil -Encoding UTF8

# Lista de correspondencia en CSV (modalidad «Tabla de correspondencia»)
$csv = @('Nombre original;Nuevo nombre') + (0..($Cantidad - 1) | ForEach-Object { "$($originales[$_]);$($nuevos[$_])" })
Set-Content -Path (Join-Path $Destino 'lista_nombres.csv') -Value $csv -Encoding UTF8

Write-Host "Carpeta de demostración: $carpeta"
Write-Host "Proceso guardado:        $rutaPerfil"
Write-Host "Lista CSV:               $(Join-Path $Destino 'lista_nombres.csv')"
