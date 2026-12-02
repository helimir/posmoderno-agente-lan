# AGENTS.md — Agente LAN de impresión (POS Moderno)

Servicio **nativo de Windows** (.NET 10) que vive en el PC de la caja y
**escribe los bytes ESC/POS que el servidor congela**. Es la otra mitad del
canal de impresión del greenfield `posmodernov2` (`D:\htdocs\pos-moderno-v2`).

> **El servidor genera el ticket; el agente solo lo escribe.** Esa frase es el
> contrato entero. Si el agente interpreta, recompone, recorta o reordena un
> ticket, está fuera de specification.

---

## 1. Qué es y qué NO es

**ES**: un cliente del canal de impresión que (1) se registra, (2) hace
long-poll de los trabajos, (3) escribe los bytes en una impresora, (4) informa
del resultado y (5) deja constancia local de lo que ya imprimió.

**NO ES**: un generador de tickets, un interpretador de ESC/POS, un gestor de
colas, un driver de impresora, ni un puente USB. **El corte del papel viaja
DENTRO de los bytes** (`GS V 65` al final): el agente no decide cuándo cortar.

**NO ES** tampoco un cliente del sync legacy: ese protocolo es del servidor
(`SYNC_LEGACY_ADAPTER_ENABLED`), no del agente.

## 2. El contrato con el servidor (cerrado, no se negocia)

El servidor es `posmodernov2` (Laravel). Su especificación ejecutable están
sus tests: `tests/Feature/Print/Agent*.php`, `PrintAgentControllerTest.php` y
`PrintAgentResultOwnershipTest.php`. **Esos tests son el contrato**: si algo
difiere de ahí, el que está mal es este repositorio.

**Cinco endpoints**, todos en `/api`, y **TLS obligatorio** para todos
(`PrintAgentRequireTls`). El agente lo respeta con una sola excepción: el
`http://` hacia el **loopback**, y solo en desarrollo (§10.11).

| Método y ruta | Autenticación | Qué envía | Qué recibe |
|---|---|---|---|
| `POST /print-agents/register` | cabecera `X-Registration-Secret` | `{ name, store_id, instance_id }` | `{ status: "registered", agent_id, instance_id, replaced: bool, token }` — **el token en claro, UNA vez** |
| `POST /print-agents/heartbeat` | `Bearer` + `X-Agent-Id` | `{ printers: [{ key, name, profile? }], capabilities? }` (cuerpo opcional) | `{ status: "ok", pending_jobs, poll_after_ms, server_time, printers, capabilities }` |
| `GET /print-agents/jobs?wait=N` | `Bearer` + `X-Agent-Id` | — | `{ jobs: [{ job_id, payload_b64, payload_sha256, ... }], server_time }` |
| `POST /print-jobs/{id}/result` | `Bearer` + `X-Agent-Id` | `{ status, payload_sha256, error? }` | `{ status: "ok", job_status }` |
| `POST /print-agents/rotate` | `Bearer` + `X-Agent-Id` | `{ current_token }` | `{ status: "ok", ... }` (el token nuevo) |

**Las cabeceras de autenticación son DOS y van juntas**: `Authorization: Bearer
<token>` **y** `X-Agent-Id: <agent_id>`. El servidor resuelve la tienda **desde
el `agent_id` autenticado**, nunca desde el cuerpo: un `store_id` en el cuerpo
se **ignora**. Y al rotar el token, el anterior sigue valiendo **un rato**
(ventana de gracia), para que el token nuevo llegue sin dejar la caja muda.

**El resultado viaja con su hash**: el agente informa `payload_sha256` y el
servidor verifica que escribió **exactamente** el payload. Un hash distinto es
un rechazo, y no es una negociación: se informa del fallo.

## 3. Las reglas del dominio (las que este servicio tiene que cumplir)

1. **Los bytes se escriben tal cual.** Ni una línea más, ni una menos: el
   hash que el servidor manda es el hash que el agente tiene que escribir.
2. **El `payload_sha256` se verifica ANTES de escribir** (y el hash que se
   informa es el de lo escrito). Un payload corrupto no se imprime: se informa.
3. **El journal local es lo que hace "efectivamente una vez"**: si el proceso
   muere entre escribir el papel y avisar al servidor, el trabajo vuelve a
   ofrecerse (el lease vence) y el agente **no lo reimprime**: el journal dice
   que ya salió.
4. **El token en reposo se protege con DPAPI** (Windows), por usuario o por
   máquina. En el disco, en claro, no.
5. **Un 401 significa "revocado"**: el agente **para** y lo dice. No reintenta
   en bucle, no se auto-registra y no vuelve a pedir el secreto.
6. **El registro usa el secreto de una vez** (`php artisan ops:print-agent-registration-secret {store}`): se entrega al instalador, se guarda fuera del servidor y **rota en cada ejecución**. El agente **nunca** lo guarda.
7. **La validación de certificados no se desactiva.** Ni en pruebas, ni "para
   depurar", ni "porque el certificado es del servidor del cliente". Un
   certificado inválido es un fallo de configuración, y se dice.
8. **El `http://` solo se admite hacia el loopback, y solo en desarrollo.**
   El token viaja en la cabecera `Authorization` y el ticket lleva datos
   fiscales: sin TLS, el tráfico de la LAN vale tanto como la credencial de la
   caja. La excepción es el **loopback** (`localhost`, `127.0.0.1`, `::1`),
   donde el tráfico no sale de la máquina. **La validación de certificados no
   se toca**: en `http://` no hay certificado, y en `https://` sigue mandando la
   validación normal (§10.11).

## 4. Los dos escritores

El destino de impresión es **un dato del destino en el servidor**
(`print_targets`), y el agente lo aplica:

- **TCP** (`host:port`, el caso de la impresora de red).
- **Puerto serie/COM** (el caso de la térmica USB del mostrador, que se
  expone como un puerto COM con un driver que acepta ESC/POS en crudo).

Los dos escriben **los mismos bytes** y no saben nada del ticket.

## 5. Las trampas (el repo del servidor ya las pagó)

- **La `instance_id` es la identidad**, no el nombre: dos instalaciones con el
  mismo nombre **no** se pisan, y un re-registro de la **misma**
  `instance_id` es el reinstalado (y el token anterior muere). El nombre es una
  etiqueta.
- **El token de una tienda no imprime en otra**: por eso van las dos
  cabeceras.
- **El heartbeat es honesto**: informa de lo que el agente **puede** hacer, y
  el servidor cuenta lo que le corresponde a **esa** tienda. Un agente no
  anuncia printers que no tiene.
- **La propiedad decide, no el estado**: un trabajo sin dueño puede ser
  reclamado por el agente que lo imprimió (para cerrarlo) sin volver a
  imprimirlo.
- **Si la cola está parada**, el trabajo se queda en el servidor: el agente no
  improvisa ni reescribe nada.

## 6. La forma del repositorio

```
src/PosModerno.Agent/          el servicio (consola O servicio de Windows: el MISMO binario)
  Configuration/                la configuración (appsettings.json), sin secretos en el código
  Registration/                 el registro con el secreto de una vez
  Authentication/               el token en reposo (DPAPI)
  Transport/                    el cliente HTTP y el bucle de long-poll
  Printing/                     los escritores (TCP y COM) y el contrato de escritura
  Journal/                      el journal local del "efectivamente una vez"
tests/PosModerno.Agent.Tests/   xUnit
```

**Un binario, dos modos**: instalado como servicio de Windows en la caja, y
ejecutable en consola para que el técnico del cliente pueda depurar (`--console`).

## 7. Cómo se trabaja

- **TDD estricto**: el test primero en rojo, y el nombre del test **en
  español** declarando la regla que fija. La suite: `dotnet test`.
- **C# e identificadores en inglés**; los **comentarios de dominio en
  español** (igual que en el v2).
- **Commits convencionales en inglés**, sin `Co-Authored-By`.
- **El servicio es un servicio**: se registra en Windows, arranca solo, y
  **sobrevive a un reinicio del PC**. Un programa que hay que lanzar a mano no
  es un servicio.
- **El log es un log**: va al Event Log de Windows o a un fichero rotado, con
  fecha, y **nunca** lleva el token.
- **La CI** corre `dotnet restore` → `dotnet build` → `dotnet test` en
  Ubuntu **y** en Windows (el servicio es de Windows: probarlo en Linux no
  prueba el servicio).

## 8. Lo que este repositorio NO hace

- **No genera tickets** (eso es del servidor, y lo hace con el MISMO modelo de
  plantilla que el ESC/POS: el papel y la pantalla cuentan lo mismo).
- **No talks con el SENIAT** (eso es el canal fiscal del servidor, y hoy está
  bloqueado por el Manual Técnico del art. 41).
- **No migra datos** (el histórico no se migra; el agente solo imprime).
- **No habla con el legacy** (el `sync.php` es del servidor maestro).

## 9. Referencias

| Qué | Dónde |
|---|---|
| El servidor | `D:\htdocs\pos-moderno-v2` (`main`) |
| La especificación ejecutable del contrato | `tests/Feature/Print/Agent*.php` y `PrintAgent*Test.php` |
| Las rutas y los middleware | `routes/api.php`, `app/Http/Middleware/PrintAgent*.php` |
| El generador y el congelado de los bytes | `app/Print/EscposRenderer.php`, `app/Print/PrintJobDispatcher.php` |
| La decisión estructural | `D:\htdocs\pos-moderno-v2\docs\adr\0005-bytes-escpos-en-el-servidor.md` |

## 10. Lo que la implementación decidió (2026-12-01)

Estas decisiones **no cambian el contrato** de las secciones anteriores; son
las que diambil al escribir el código, y conviene conocerlas para no
"arreglar" algo que esta bien.

### 10.1 El nucleo es portable y el servicio es de Windows

**El proyecto es UNO, con TFM `net10.0`** (no `net10.0-windows`). Se registra
el servicio con `Microsoft.Extensions.Hosting.WindowsServices`, que:

- publica un ensamblado `lib/net10.0` (portable) — comprobado en el paquete
  10.0.0, no en la documentacion;
- `UseWindowsService()`/`AddWindowsService()` son **conscientes del contexto**:
  solo activan el lifetime de servicio si el proceso lo arranco el
  administrador de servicios (`WindowsServiceHelpers.IsWindowsService()`).

Por eso **no hay un proyecto aparte solo-Windows**: la CI compila y prueba el
mismo TFM en Ubuntu y en Windows, y el binario publicado es uno solo.

Lo que **si** es exclusivo de Windows, y por diseño:

- `DpapiTokenStore` (el token en reposo): **se niega a funcionar** fuera de
  Windows, en vez de escribir el token en claro.
- `SerialPrinterWriter` (el puerto COM): falla con un motivo claro fuera de
  Windows.
- Los comandos `install`/`uninstall`/`start`/`stop`/`status`: en Linux dicen
  que no hay servicio.

### 10.2 Los nombres de los tests

El nombre del metodo va **en ingles** (los identificadores son ingles) y el
`DisplayName` va **en espanol**, declarando la regla que fija:
`[Fact(DisplayName = "el hash se verifica ANTES de escribir")]`. Es la
convencion de todo el repositorio.

### 10.3 El hash que se informa

Cuando el payload **no cuadra** con su hash, no se escribe nada y se informa
el fallo **con el hash del TRABAJO**, no con el hash de los bytes received.
El servidor exige que el `payload_sha256` del resultado sea el del trabajo:
informar el hash corrupto daria un 422 y el trabajo se volveria a ofrecer
para siempre.

### 10.4 El journal y el fallo

En el journal, `Failed` **tambien es terminal**: un trabajo que ya se intento
no se reimprime. Lo que se reintenta es el **ticket**, desde el backoffice,
con un trabajo **nuevo** (`reason = 'reprint'`).

### 10.5 El secreto de registro

El secreto **no se guarda** en el almacen, ni en el journal, ni en el log. El
agente, ademas, **borra `RegistrationSecret` de `appsettings.json`** despues
de usarlo (si puede; si el fichero esta en solo lectura, lo dice en el log y
el tecnico lo borra a mano). El servidor ya lo rota en cada emision.

### 10.6 El log

El log va a un fichero rotado (`agente.log`, con la fecha en el nombre cuando
rota), **nunca** al Event Log de forma obligatoria: el README dice donde
esta. Ademas hay un **ocultador de secretos** (`SecretRedactor`) que
sustituye el token y el secreto de registro por `***` en cualquier linea, por
si acaso.

### 10.7 El español del codigo, sin tildes

Los **comentarios de dominio del codigo fuente van en español y SIN TILDES**
(`configuracion`, `peticion`, `impresion`, `ningun`). Es la misma convencion
que usa el servidor (`pos-moderno-v2`): sus clases de impresion escriben
`configuracion`, `rotacion` y `estado_invalido` sin tildes, y sus
identificadores tampoco las llevan.

El motivo es practico: un fuente ASCII no tiene problema de codificacion en
ningun editor, en ninguna maquina y en ningun `diff`. Los textos que lee una
persona (el README, este AGENTS.md, los mensajes que el agente imprime en
consola) **si** llevan tildes.

### 10.8 El journal registra el INTENTO antes del papel (F3, 2026-12-02)

**REGLA que fija esta clase: el journal se escribe ANTES de los bytes.**

El orden completo es: `journal (Attempted)` -> **papel** -> `journal (Printed)`
-> `servidor`. Y la linea del intento va con *flush a disco*: esta en el disco
antes de que el escritor reciba un solo byte.

Por que: si el journal se escribiera **despues** del papel, un proceso que
muriese entre los dos dejaria el trabajo **sin rastro**. El lease venceria, el
barrido lo devolveria a `queued`, el agente lo volveria a recibir, su
`FindAsync` no encontraria nada y **imprimiria el mismo ticket otra vez**. Y un
ticket duplicado es PEOR que un ticket pendiente: el papel ya salio y nadie
puede saber que salio dos veces.

Con el intento por delante, **cualquier** entrada previa de un `job_id`
(`Attempted`, `Printed` o `Failed`) significa "esto ya se toco": no se
reimprime, se cierra el trabajo y se dice.

Y QUE SE INFORMA DE UN `Attempted` SIN `Printed`: **`failed`**. El agente no
puede saber si el papel salio, y afirmar que si seria mentir: un ticket
perdido en silencio es PEOR que un ticket fallido y visible. El `failed` deja
el trabajo en el backoffice, a la vista, para que el operador decida (y lo
que se reintenta es el ticket, con un trabajo NUEVO).

### 10.9 `install` comprueba antes de llamar a `sc.exe`

Antes de registrar el servicio se comprueba, y se dice lo que falte:

1. **El ejecutable existe** en la ruta. Si no existe, no se registra el
   servicio: un servicio que no arranca es peor que no registrarlo.
2. **La sesion tiene permisos de administrador.** El agente **no se inventa**
   ninguno ni pide que se le eleve nada: lo dice y el tecnico lo repite desde
   una consola de administrador.

Y EL `DisplayName` **no** lleva las comillas escapadas: el analizador de
`sc.exe` las quita, y el nombre del servicio se veria con comillas dentro.

### 10.10 El `binPath` se prueba y SE COMPRUEBA (F3, 2026-12-02)

**El analizador de `sc.exe` no esta documentado**, y con un camino CON
ESPACIOS la forma equivocada no da error: `sc.exe` responde con su texto de
uso y no registra nada. Eso lo vio la CI de Windows (que corre con permisos de
administrador) y no lo veia nadie en local.

Por eso el agente:

1. **prueba las formas conocidas, en orden** (`BinPathForm.Bare` y
   `BinPathForm.Escaped`), y se queda con la primera que el gestor de
   servicios ACEPTE;
2. **comprueba lo que quedo registrado** (`sc qc`): el `ImagePath` tiene que
   ser el ejecutable que se pidio. Un camino con espacios registrado SIN
   comillas es un servicio que no arranca, y es mejor enterarse en el
   `install` que en la caja.

### 10.11 El loopback en claro: la excepcion, y las TRES ramas (2026-12-02)

**EL HECHO**: el agente se negaba a arrancar con un `http://` en
`Server.BaseUrl`, y el servidor, en su entorno `local`, **NO exige TLS**
(`PrintAgentRequireTls` exonera `local` y `testing`). O sea: el agente no
podia hablar con el servidor de desarrollo ni con el de las pruebas, y sin eso
no habia forma de probar el canal de extremo a extremo.

**LA REGLA, Y SON TRES RAMAS Y NINGUNA MAS** (la fija
`Configuration/ServerEndpointPolicy.cs` y la comprueba
`AgentConfigurationValidator`):

| La URL | Qué pasa | El mensaje |
|---|---|---|
| `https://…` | **Siempre.** Es la regla. | — |
| `http://` hacia el **loopback** (`localhost`, `127.0.0.1`, `::1`) | **Solo si la excepcion esta permitida.** | — (y el arranque avisa) |
| `http://` hacia **cualquier otro host** | **Nunca.** | `Server.BaseUrl tiene que ser HTTPS: '<url>'. La validacion de certificados no se desactiva nunca.` |

**Y COMO SE DISTINGUE EL DESARROLLO DE LA PRODUCCION: POR EL ENTORNO DEL
PROCESO.** La opcion es `Server.AllowInsecureLoopback`, y es **triestado**:

- **sin declarar** (`null`): lo decide el **entorno** del proceso
  (`DOTNET_ENVIRONMENT`). `Development` lo permite; cualquier otro —el
  `Production` por defecto, y el del servicio de Windows instalado— **no lo
  permite**. Es la misma idea que el servidor: `PrintAgentRequireTls` exonera
  `local` y `testing` **por entorno**, no por configuracion.
- **`false`**: apaga la excepcion, tambien en desarrollo.
- **`true`**: la enciende, tambien en produccion (una decision explicita del
  operador).

**POR QUE EL ENTORNO Y NO EL VALOR POR DEFECTO DE LA CONFIGURACION**: porque
el valor por defecto de un fichero es un valor que se puede olvidar. Una
caja que se instala con el ejemplo de configuracion tiene que quedar con el
TLS puesto **sin que nadie haya que declarar nada**. Con el entorno, el
silencio significa "produccion", y el silencio es la opcion segura.

**Y EL AGENTE LO DICE EN VOZ ALTA**: cuando arranca con el canal en claro, el
log de arranque lleva un aviso (`Logging/StartupNotifier.cs`) que dice las tres
cosas: que va **EN CLARO**, **por que** se permite (el loopback: el trafico no
sale de la maquina) y **A QUIEN** va (el host). Un aviso sin destinatario no
dice nada.

**Y LO QUE NO SE TOCA**:

- **La validacion de certificados.** No hay certificado en `http://`, y en
  `https://` sigue mandando la validacion normal. El manejador HTTP sigue sin
  `ServerCertificateCustomValidationCallback` (la prueba lo afirma).
- **El ocultador de secretos.** El token y el secreto de registro no se
  aflojan: lo que viaja en claro es el trafico de la caja, y solo dentro de la
  propia maquina.

### 10.12 La SIMETRIA: cuando no se puede resolver, se dice con un motivo

**REGLA que fija esta seccion**: *el agente, cuando NO puede resolver el
canal o la tienda, lo dice CON UN MOTIVO* — igual que el servidor, que cuando
no puede resolver el entorno de emision dice "El perfil fiscal X no tiene
ningun entorno de emision" en vez de callarse.

Y NO SE INVENTA: el codigo ya lo dice, y el trabajo es que lo diga **con el
nombre de lo que no se pudo resolver**:

- **El canal** (`Agent/PrintAgentRunner.cs`): un fallo de red tiene su propio
  `catch`, y dice "El agente no pudo hablar con el servidor **{host}**:
  **{motivo}**". Antes decia "Fallo inesperado en el bucle del agente", que no
  dice ni con quien ni por que — y el fallo de red es el mas esperado de
  todos.
- **La tienda** (`Registration/AgentRegistrationService.cs`): un **rechazo** del
  servidor al registrarse (un 4xx, que `AgentApiException.IsTransient` ya
  separaba de lo pasajero) se convierte en un `AgentRegistrationException` que
  dice "El servidor no registro al agente de la tienda **{store}**: **{motivo}**.
  No se reintenta: es una decision del servidor o un problema de
  configuracion". Sin eso, el agente se quedaba pidiendo un token que no iba
  a llegar, y el motivo se perdia en un "Se reintenta" que no era verdad.




