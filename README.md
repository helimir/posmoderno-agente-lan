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
- **Acceso al servidor** del POS por **HTTPS** (el canal exige TLS). La única
  excepción es el **loopback** (`localhost`, `127.0.0.1`, `::1`), y solo en
  desarrollo: ver [El canal y el TLS](#el-canal-y-el-tls).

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
| `Server.BaseUrl` | La URL del servidor. **Siempre HTTPS**: el token viaja en la cabecera `Authorization` y el ticket lleva datos fiscales. La única excepción es el `http://` hacia el **loopback**, y solo si la excepción está permitida. | (obligatoria) |
| `Server.AllowInsecureLoopback` | Si se permite el `http://` hacia el **loopback**. **Sin declararlo, lo decide el entorno del proceso**: `Development` lo permite, cualquier otro no. Declararlo manda sobre el entorno. | (lo decide el entorno) |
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

## El canal y el TLS

El token del agente viaja en la cabecera `Authorization` y el ticket lleva
datos fiscales: sin TLS, el tráfico de la LAN vale tanto como la credencial de
la caja. Por eso el canal es **HTTPS**, y hay **tres ramas y ninguna más**:

| La URL del servidor | Qué pasa |
|---|---|
| `https://pos.ejemplo.com` | **Siempre.** Es la regla. La validación de certificados sigue igual. |
| `http://localhost:8000` (o `127.0.0.1`, o `::1`) | **Solo si la excepción está permitida.** El tráfico no sale de la máquina, así que el token no viaja por la red. |
| `http://192.168.1.10:8000` (o cualquier otro host) | **Nunca.** El agente no arranca, con el mismo error de siempre. |

### Cuándo está permitida la excepción

**Lo decide el entorno del proceso**, no el código:

- **`Development`** → la excepción está **permitida**. Es lo que permite probar
  el canal contra el servidor de desarrollo, que en `local` no exige TLS.
- **Cualquier otro entorno** (`Production`, y el que trae el servicio de
  Windows instalado) → la excepción está **apagada**. Una caja no habla en
  claro.

El entorno se declara con la variable de entorno `DOTNET_ENVIRONMENT`:

```powershell
$env:DOTNET_ENVIRONMENT = "Development"
.\PosModerno.Agent.exe --console
```

Y **`Server.AllowInsecureLoopback` manda sobre el entorno** cuando está
declarado: `false` apaga la excepción incluso en desarrollo, y `true` la
enciende incluso en producción (una decisión explícita del operador).

### Y el agente lo dice en voz alta

Cuando arranca con el canal en claro, el **log de arranque** lleva un aviso
que dice las tres cosas: que va **en claro**, **por qué** se permite (el
loopback: el tráfico no sale de la máquina) y **a quién** va (el host):

```
[WRN] (PosModerno.Agent.Logging.StartupNotifier) El servidor localhost se alcanza EN CLARO
(http, sin TLS): el token y los bytes del ticket viajan sin cifrar. Solo se permite porque el
destino es el LOOPBACK de esta maquina (localhost, 127.0.0.1 o ::1): el trafico no sale de la
maquina. En cualquier otro host el agente NO arranca.
```

Sin excepción no hay aviso: con `https://` el arranque es silencioso, porque no
hay nada que avisar.

### Lo que NO cambia

- **La validación de certificados no se toca.** En `http://` no hay certificado
  que validar; en `https://` sigue mandando la validación normal, sin
  excepciones ni atajos.
- **El token y el secreto de registro no se aflojan.** Lo que viaja en claro es
  el tráfico de la caja, y solo dentro de la propia máquina.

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
| «Server.BaseUrl tiene que ser HTTPS» | La URL es `http://` y la excepción del loopback no está permitida. O el host no es el loopback (entonces **nunca** se admite), o el entorno no es `Development` (o `AllowInsecureLoopback` está en `false`). |
| «El servidor no pudo hablar con el servidor…» | El agente no llegó al servidor: el motivo está en la misma línea (la red, el DNS, el servidor caído). Se reintenta con espera creciente. |
| «El servidor no registró al agente de la tienda N…» | El servidor **rechazó** el registro y dice por qué (la tienda no existe, el secreto no coincide, el canal está apagado). No se reintenta: es una decisión del servidor o un problema de configuración. |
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
