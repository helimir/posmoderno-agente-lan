# Agente LAN de impresión — POS Moderno

Este servicio se instala en el **PC de la caja** y hace una sola cosa:
**escribe en la impresora térmica los tickets que el servidor ya ha
generado**.

El servidor compone el ticket (en ESC/POS), lo **congela** y se lo entrega
aquí; este servicio lo escribe en la impresora y le informa del resultado. **El
agente no interpreta el ticket**: ni lo recompone, ni lo recorta, ni decide
cuándo cortar el papel (el corte viaja dentro de los bytes).

## Qué necesita

- **Windows 10/11 o Windows Server 2019+** (x64).
- **Una impresora térmica** de 80 mm con su driver instalado. Se admiten:
  - **impresora de red** (TCP, `host:puerto`, normalmente el 9100);
  - **térmica USB** expuesta como un **puerto COM** por un driver que acepte
    ESC/POS en crudo.
- **Acceso al servidor** del POS por **HTTPS** (el canal exige TLS).

**No hace falta instalar .NET**: el binario se publica *self-contained* (un solo
fichero, con su propio runtime).

## Instalación

1. Descargue el paquete `posmoderno-agente-lan-win-x64.zip` y descomprímalo
   en `C:\Program Files\PosModerno\agente-lan\`.
2. Copie `appsettings.example.json` a `appsettings.json` y rellénelo:

```json
{
  "Server": { "BaseUrl": "https://pos.ejemplo.com", "StoreId": 1 },
  "Agent": { "Name": "Caja del mostrador", "InstanceId": "caja-01", "PollingSeconds": 25 },
  "RegistrationSecret": "",
  "Printers": [ { "Key": "TERM-01", "Name": "Termica mostrador", "Transport": "tcp", "Host": "192.168.1.50", "Port": 9100 } ]
}
```

La configuración completa, con sus valores por defecto:

| Clave | Qué es | Por defecto |
|---|---|---|
| `Server.BaseUrl` | La URL del servidor. **Siempre HTTPS**: el token viaja en la cabecera `Authorization` y el ticket lleva datos fiscales. | (obligatoria) |
| `Server.StoreId` | La tienda del agente. | (obligatoria) |
| `Agent.Name` | La etiqueta del agente. **No es una clave**: dos cajas con el mismo nombre no se pisan. | (obligatoria) |
| `Agent.InstanceId` | La identidad de la **instalación**. Un re-registro de la misma `instance_id` es el terminal reinstalado y mata el token anterior. | (obligatoria) |
| `Agent.PollingSeconds` | Espera del long-poll **antes** de que el servidor diga cuánto esperar. Después manda el servidor. | `25` |
| `Agent.ClearRegistrationSecretAfterUse` | Si el agente borra el secreto de registro de la configuración después de usarlo. | `true` |
| `Agent.RotateTokenAfterHours` | Cada cuántas horas se rota el token. `0` = nunca (la rotación la decide el operador). | `0` |
| `RegistrationSecret` | El secreto de registro. **De un solo uso**: el agente lo consume y lo borra. | `""` |
| `Printers[]` | Los destinos de impresión (ver abajo). | (obligatorio al menos uno) |
| `DataDirectory` | Donde viven el journal, el token cifrado y el log. | `C:\ProgramData\PosModerno\agente-lan` |
| `TokenStore.Scope` | `LocalMachine` (servicio) o `CurrentUser`. | `LocalMachine` |
| `TokenStore.Path` | El fichero del token cifrado. | `{DataDirectory}/token.dat` |
| `Logging.Directory` | Donde vive el log. | `{DataDirectory}` |
| `Logging.MaxFileSizeBytes` | Tamaño máximo del log antes de rotarlo. | `10485760` |
| `Logging.MinimumLevel` | `Trace`, `Debug`, `Information`, `Warning`, `Error` o `Critical`. | `Information` |

Los dos transportes de impresión:

```json
{ "Key": "TERM-01", "Name": "Termica mostrador", "Transport": "tcp", "Host": "192.168.1.50", "Port": 9100 }
{ "Key": "TERM-02", "Name": "Termica USB", "Transport": "com", "SerialPort": "COM3", "BaudRate": 9600 }
```

La **clave** (`Key`) es el `printer_key` que travels en cada trabajo: es el
destino que el servidor elige. Si un trabajo pide una impresora que este
agente no tiene, **no se imprime en otra**: se informa del fallo.

3. **El secreto de registro** lo genera el administrador del servidor:

```bash
php artisan ops:print-agent-registration-secret 1
```

Se entrega **al instalador, en mano**, y **rota en cada ejecución**: es de un
solo uso. Póngalo en `RegistrationSecret` y **bórrelo de ahí cuando el
agente se haya registrado** (el agente lo consume en el registro, no lo
guarda en ningún sitio y, si puede, lo borra él mismo de la configuración).

4. Instale el servicio de Windows:

```powershell
.\PosModerno.Agent.exe install
```

El servicio arranca solo y sobrevive a los reinicios. Para depurar en consola:

```powershell
.\PosModerno.Agent.exe --console
```

## Los comandos

| Comando | Qué hace |
|---|---|
| `PosModerno.Agent.exe` ó `--console` | Trabaja: en consola, o como servicio si lo arrancó Windows. |
| `PosModerno.Agent.exe install` | Instala el servicio de Windows (arranque automático y reinicio ante fallo). |
| `PosModerno.Agent.exe uninstall` | Quita el servicio de Windows. |
| `PosModerno.Agent.exe start` / `stop` | Arranca o para el servicio. |
| `PosModerno.Agent.exe status` | Pregunta por el estado del servicio. |
| `PosModerno.Agent.exe rotate` | Rota el token del agente y guarda el nuevo. |
| `PosModerno.Agent.exe --help` | Muestra el uso. |

## Qué se puede ver

- **El log**: `C:\ProgramData\PosModerno\agente-lan\agente.log` (rotado).
- **El estado**: `Get-Service PosModernoAgente`.
- **El journal**: `C:\ProgramData\PosModerno\agente-lan\journal.jsonl` — el
  registro de lo que **ya se tocó**. Por cada trabajo hay una línea del
  **intento**, escrita *antes* del papel, y, si salió bien, otra de
  **impreso**. Es lo que impide imprimir dos veces el mismo ticket si el
  equipo se reinicia entre escribir el papel y avisar al servidor.

Ni el log ni el journal llevan nunca el token ni el secreto de registro.

## Problemas frecuentes

| Síntoma | Qué significa |
|---|---|
| `401` en los logs | El token fue **revocado** en el servidor. El agente **para**: hay que volver a registrarlo (el registro **reemplaza** la fila y entrega un token nuevo). |
| El servicio no imprime nada | Compruebe que el interruptor `PRINT_LAN_AGENT_ENABLED` está **encendido** en el servidor, y que la tienda del agente es la del destino de impresión. |
| La impresora no responde | Pruebe el destino: `Test-NetConnection <host> -Port <puerto>`. El agente **no** reescribe ni reintenta con otros bytes: informa del fallo. |
| «error de TLS» | El certificado del servidor no es válido **para ese nombre**. Se **no** desactiva la validación: se corrige el certificado. |
| «no hay secreto de registro» | El agente no tiene token guardado y `RegistrationSecret` está vacío. Pida un secreto al administrador del servidor. |

## Desarrollo

```bash
dotnet build
dotnet test
```

El núcleo (el contrato, el transporte, el journal) es **portable** y se
prueba en Linux; el servicio de Windows es una capa encima que se registra
con `Microsoft.Extensions.Hosting.WindowsServices` (que no hace nada fuera de
Windows). El binario es **uno**: instalado como servicio, o en consola.

Las reglas del repositorio (el contrato con el servidor, las trampas del
dominio y cómo se trabaja) están en **[AGENTS.md](AGENTS.md)**.
