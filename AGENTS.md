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
(`PrintAgentRequireTls`):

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
