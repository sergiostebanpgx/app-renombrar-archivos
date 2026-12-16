# Renombrador Masivo

Aplicación de escritorio para Windows 10/11 que renombra cientos o miles de archivos de forma masiva, rápida y segura, relacionando cada nombre original con su nombre nuevo. Incluye vista previa con validaciones, deshacer, registro exportable y recuperación ante cierres inesperados.

- **Ejecutable:** `dist\RenombradorMasivo.exe` (un único archivo; no requiere instalar .NET)
- **Guía de uso:** [docs/GUIA_RAPIDA.md](docs/GUIA_RAPIDA.md) (también disponible dentro del programa con F1)

## Tecnología

| Componente | Elección | Motivo |
|---|---|---|
| Plataforma | .NET 10 (C# 14) | Soporte a largo plazo, rápido, sin dependencias externas |
| Interfaz | Windows Forms, alta resolución PerMonitorV2 | Nativa, liviana y estable en Windows 10/11 |
| Distribución | Publicación autocontenida en un solo archivo, comprimida | El usuario solo copia el `.exe` |
| Diseño | Sistema visual del portafolio: fondo `#101012`, tarjetas `#17171a`, vidrio oscuro, botones en píldora, DM Sans + Bricolage Grotesque (marca) | Fuentes incrustadas en el `.exe` (OFL), ver `Resources/Fonts/LICENCIA-FUENTES.txt` |
| Excel/CSV | Lector/escritor `.xlsx` propio (ZIP + XML) y CSV con detección de separador y codificación | Sin librerías de terceros |

## Estructura

```
RenombradorMasivo.sln
├─ src/RenombradorMasivo.Core     Motor sin interfaz (net10.0): todo lo que decide y toca archivos
│   ├─ FileScanner.cs             Escaneo de carpetas (subcarpetas, ocultos, orden natural)
│   ├─ FileNameRules.cs           Reglas de nombres de Windows, extensiones, limpieza de texto pegado
│   ├─ TabularData.cs             Listas pegadas, tablas de Excel, CSV y XLSX
│   ├─ PlanBuilder.cs             Correspondencias y validaciones → vista previa (RenamePlan)
│   ├─ RenameExecutor.cs          Renombrado seguro, deshacer y recuperación
│   ├─ RenameJournal.cs           Registro en disco paso a paso e historial
│   └─ Reports.cs                 Exportación a Excel/CSV y procesos guardados (.renombrador)
├─ src/RenombradorMasivo.App      Interfaz WinForms (net10.0-windows)
│   ├─ MainForm.cs / .Actions.cs  Ventana principal (diseño / comportamiento)
│   ├─ Dialogs.cs                 Confirmación, progreso, resultado, historial, ayuda
│   └─ UI/                        Tema (tokens de color y tipografía), controles propios, mensajes oscuros
├─ tests/RenombradorMasivo.Tests  69 pruebas automáticas (xUnit)
├─ tools/                         crear-demo.ps1 (carpeta de prueba), make-icon.ps1, make-fonts.py (fuentes estáticas)
└─ build.ps1                      Pruebas + publicación del .exe
```

La interfaz no contiene reglas de negocio: solo arma los pares (original, nuevo) según la modalidad, a partir de los archivos marcados, y muestra el plan que devuelve `PlanBuilder`. El plan también recibe qué archivos están marcados: uno desmarcado nunca se renombra. Para agregar una modalidad nueva basta con generar `NamePair` y reutilizar el resto.

## Cómo garantiza la seguridad

1. **Plan antes de actuar.** `PlanBuilder` resuelve cada nombre original (con o sin extensión, sin distinguir mayúsculas, normalización Unicode) y marca: no encontrado, ambiguo, repetido, nombre nuevo duplicado, ya existente, caracteres inválidos, nombres reservados, punto o espacio final, longitud de nombre y de ruta. Los choques se recalculan hasta estabilizarse: si un archivo no puede moverse, su nombre sigue ocupado.
2. **Revalidación.** Antes de ejecutar se vuelve a leer la carpeta; si el plan cambió, no se ejecuta.
3. **Ejecución en fases.** Los archivos cuyo nombre actual otro archivo va a ocupar (intercambios, cadenas, ciclos, cambios solo de mayúsculas) pasan primero por un nombre temporal; el resto se renombra directo. `File.Move` nunca sobrescribe.
4. **Registro escrito antes de seguir.** Cada movimiento se anota en `%LOCALAPPDATA%\RenombradorMasivo\Registros\*.rmlog` en el momento. Un marcador `.pendiente` indica una operación sin terminar: al iniciar, el programa ofrece restaurarla.
5. **Fallos parciales.** Si un archivo falla (por ejemplo, abierto en otro programa), vuelve a su nombre original. Si ese nombre quedó ocupado, se guarda como «nombre (original 1).ext». Nunca se pierde un archivo.
6. **Deshacer.** Se ejecuta con el mismo motor (también en fases) y marca por fila lo revertido. Sirve para deshacer de forma parcial o repetida.

## Compilar

Requisitos para compilar (no para usar): SDK de .NET 10.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Ejecuta las pruebas y publica `dist\RenombradorMasivo.exe`. Solo pruebas: `dotnet test`.

Para probar con datos de ejemplo (incluye errores intencionales):

```powershell
powershell -ExecutionPolicy Bypass -File tools\crear-demo.ps1
```

Luego abra el `demo.renombrador` que se crea (arrástrelo a la ventana).

## Pruebas realizadas

- **69 pruebas automáticas**: análisis de texto pegado de Excel, CSV (UTF-8 y Windows-1252), XLSX (ida y vuelta), reglas de Windows, correspondencia por posición y por nombre, duplicados, choques, intercambios y ciclos, cascadas de errores, extensiones, subcarpetas, numeración.
- **Pruebas reales en disco** con 1, 10, 1.000 y 5.000 archivos y la lista en orden **invertido**. Cada archivo contiene su nombre original, y después de renombrar se verifica que cada nombre nuevo tenga exactamente el contenido esperado (sin inversiones ni asignaciones cruzadas). Luego se deshace y se verifica que todo vuelve a su lugar.
- **5 escenarios aleatorios** de 300 archivos con permutaciones, intercambios y nombres nuevos mezclados, con verificación de contenido y deshacer.
- **Errores**: archivo bloqueado por otro programa (dentro de un intercambio), destino creado después de la vista previa, original borrado, cancelación a mitad de proceso, cierre inesperado simulado y su recuperación, deshacer con archivos modificados después.
- **Prueba de punta a punta con el `.exe` publicado**: 3.000 archivos en orden invertido, renombrados en 1,9 s con 0 correspondencias incorrectas.

Rendimiento medido (disco SSD con antivirus activo): ~5.000 archivos en ~4 s, y deshacer en un tiempo similar.
