# Renombrador Masivo — Guía rápida

Programa para Windows 10 y 11 que renombra cientos o miles de archivos de una vez, relacionando cada nombre actual con su nombre nuevo. Antes de tocar nada muestra una vista previa, y cualquier operación se puede deshacer.

---

## Instalación

No requiere instalación ni permisos de administrador.

1. Copie `RenombradorMasivo.exe` a cualquier carpeta (por ejemplo, el Escritorio o `Documentos`).
2. Haga doble clic para abrirlo.

> Si Windows muestra «Windows protegió su PC» (SmartScreen), pulse **Más información → Ejecutar de todas formas**. Este aviso aparece con los programas nuevos que no tienen firma digital comercial.

No hace falta instalar .NET ni nada más: todo va dentro del `.exe`.

---

## La ventana

Arriba, la **barra superior** con la carpeta (paso 1) y los accesos a procesos guardados, historial y ayuda.
En el centro, **tres columnas a toda la altura**: Archivos · Nuevos nombres · Vista previa. Puede ajustar su ancho arrastrando el espacio entre ellas; el programa recuerda los anchos.
Abajo, la **barra de acciones** con Deshacer, Exportar, las opciones y el botón **RENOMBRAR**, siempre a la vista.
Si una columna queda angosta, se ocultan solas las columnas secundarias (tipo, fecha, detalle); el detalle de cada fila aparece al pasar el mouse o al seleccionarla, abajo a la izquierda.

## Uso en 4 pasos

| Paso | Qué hacer |
|---|---|
| **1 · Carpeta** | Pulse **Seleccionar carpeta**, o arrastre la carpeta a la ventana. El programa lista todos los archivos. |
| **2 · Archivos** | **Marque con la casilla** los archivos que desea renombrar (vienen todos marcados; con **Ninguno** puede desmarcarlos y marcar solo los que necesite). La tabla se ordena por nombre de menor a mayor (A→Z). Pulse **Copiar nombres marcados**: se copian uno por línea, en ese orden, listos para pegar en Excel. |
| **3 · Nuevos nombres** | En Excel, escriba al lado de cada nombre su nombre nuevo, **en el mismo orden**. Copie la columna de nombres nuevos y péguela en **Nuevos nombres**. |
| **4 · Vista previa** | Revise la tabla: 🟢 **Listo** se renombrará; 🔴 **Error** no se tocará (el motivo aparece en «Detalle»). Pulse **RENOMBRAR ARCHIVOS** y confirme. |

Al terminar verá un resumen con cuántos archivos se renombraron y, si alguno no pudo, el motivo.

---

## Marcar los archivos a renombrar (paso 2)

- **Clic en la casilla** de una fila para marcarla o desmarcarla. **Clic en la casilla del encabezado** para marcar o desmarcar todos los visibles.
- **Varios a la vez:** seleccione las filas (Mayús+clic para un rango, Ctrl+clic para filas sueltas) y pulse **Espacio**, o use el clic derecho: *Marcar / Desmarcar las filas seleccionadas* o *Marcar solo las filas seleccionadas*.
- Los archivos **desmarcados se ven en gris y nunca se renombran**, en ninguna modalidad, aunque aparezcan en una lista o en el Excel. En la vista previa figuran como «No marcado».
- **Orden:** por defecto la tabla se ordena por nombre de menor a mayor (A→Z), igual que el Explorador de Windows (`Doc_2` va antes que `Doc_10`). En ese orden se copian los nombres y se llena la lista de originales. Un clic en otro encabezado cambia el orden.
- **Guardar proceso** también recuerda qué archivos estaban desmarcados.

## Las tres modalidades (paso 3)

### Listas (dos listas, por posición)
La línea 1 de «Nombres originales» se relaciona con la línea 1 de «Nuevos nombres», la 2 con la 2, y así sucesivamente.

- La lista de originales se llena sola con los archivos **marcados**, en el orden de la tabla (A→Z). Al pulsar **Copiar nombres marcados** queda exactamente igual a lo copiado.
- Las dos listas se desplazan juntas para que pueda comparar línea por línea.
- Si las listas no tienen la misma cantidad de líneas, el programa avisa y le pide confirmar antes de continuar.
- Una línea vacía en «Nuevos nombres» deja ese archivo sin cambios y no desplaza a los demás.

### Excel (tabla de correspondencia)
Para cuando ya tiene una hoja con dos columnas: **Nombre original** y **Nuevo nombre**.

- En Excel, seleccione las dos columnas, copie (Ctrl+C) y pulse **Pegar desde Excel**.
- También puede pulsar **Cargar Excel/CSV…** (o arrastrar el archivo `.xlsx`/`.csv` a la ventana).
- Las filas pueden estar en cualquier orden: se relacionan por el nombre.
- Si la primera fila es un encabezado («Nombre original», «Nuevo nombre»), se reconoce automáticamente.
- **Usar archivos de la tabla** llena la primera columna con los archivos de la carpeta para que solo escriba o pegue los nuevos al lado.

### Automático
- **Numeración consecutiva:** `FACTURA_001.pdf`, `FACTURA_002.pdf`… Puede elegir el nombre base, el número inicial, la cantidad de dígitos, el separador y si el número va antes o después. También puede mantener el nombre actual y solo agregar el número.
- **Corregir extensiones duplicadas:** `factura.pdf.pdf` pasa a `factura.pdf`.

Se aplica a los archivos **marcados** en el paso 2, en el orden de la tabla (A→Z por defecto).

---

## Seguridad: qué hace el programa por usted

- **Conserva la extensión original.** Si escribe «MATRICULA_JUAN.pdf» para un PDF, no queda «.pdf.pdf». Puede copiar los nombres con o sin extensión.
- **Nunca sobrescribe.** Si el nombre nuevo ya existe en la carpeta, esa fila se marca como error.
- **Detecta antes de empezar:** nombres repetidos, archivos que no existen, archivos que aparecen dos veces, caracteres que Windows no permite (`\ / : * ? " < > |`), nombres reservados (CON, PRN, NUL…), nombres que terminan en punto o espacio y rutas demasiado largas.
- **Intercambios sin conflicto:** puede cambiar A→B y B→A en la misma operación.
- **Vuelve a revisar la carpeta** justo antes de renombrar; si algo cambió, le avisa.
- **Deshacer:** el botón **Deshacer** (barra inferior) devuelve todos los archivos a su nombre anterior, incluso después de cerrar el programa.
- **Si se apaga el equipo a mitad de proceso**, al volver a abrir el programa se ofrece restaurar los nombres.
- **Registro:** cada operación queda en **Historial**, desde donde puede exportarse a Excel (`.xlsx`) o CSV.

---

## Opciones de la vista previa

| Opción | Efecto |
|---|---|
| Evitar .pdf.pdf | Si el nombre nuevo ya trae la extensión, no se repite. Activada por defecto. |
| Reemplazar no válidos | Cambia `\ / : * ? " < > \|` por `_` en lugar de marcar error. |
| Numerar repetidos | Si dos archivos reciben el mismo nombre (o ya existe), agrega `(2)`, `(3)`… en lugar de marcar error. |

Use el selector **Mostrar** para ver solo los errores, solo los listos, etc. Con **Exportar** guarda la tabla en Excel o CSV antes de renombrar.

---

## Otras funciones

- **Guardar proceso / Abrir proceso:** guarda la carpeta, las listas y las opciones en un archivo `.renombrador` para repetir el trabajo después. También puede abrirlo arrastrándolo a la ventana.
- **Incluir subcarpetas** (botón de engranaje del paso 2): lista también los archivos de las subcarpetas. Cada archivo se renombra dentro de su propia carpeta. Si hay nombres iguales en distintas subcarpetas, use la ruta (`2024\foto.jpg`).
- **Recordar la última carpeta:** al abrir el programa se carga la última carpeta usada.
- **Arrastrar y soltar:** carpetas, archivos `.xlsx`/`.csv` y procesos `.renombrador`.

## Atajos de teclado

| Atajo | Acción |
|---|---|
| Ctrl+O | Seleccionar carpeta |
| F5 | Volver a leer la carpeta |
| Ctrl+F | Buscar archivos |
| Espacio | Marcar o desmarcar las filas seleccionadas |
| Ctrl+C | Copiar los nombres de las filas seleccionadas |
| Ctrl+V | Pegar (en las listas o en la tabla) |
| Ctrl+S | Guardar proceso |
| Ctrl+Shift+O | Abrir proceso |
| F1 | Ayuda |

## Preguntas frecuentes

**La vista previa dice «Sin cambios: ya tiene el nuevo nombre».**
Ese archivo ya fue renombrado antes; no se toca. Es normal si repite una operación.

**Algunos archivos dicen «El archivo está abierto o en uso por otro programa».**
Cierre ese archivo (por ejemplo, el PDF abierto en el lector) y vuelva a pulsar RENOMBRAR. Los que ya se renombraron aparecerán como «Sin cambios».

**¿Dónde se guardan los registros?**
En `%LOCALAPPDATA%\RenombradorMasivo\Registros`. Puede abrir esa carpeta desde **Historial → Abrir carpeta de registros**.
