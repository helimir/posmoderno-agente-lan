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

3. **El secreto de registro** lo genera el administrador del servidor:

```bash
php artisan ops:print-agent-registration-secret 1
```

Se entrega **al instalador, en mano**, y **rota en cada ejecución**: es de un
solo uso. Póngalo en `RegistrationSecret` y **bórrelo de ahí** cuando el
agente se haya registrado (el agente lo consume en el registro y no lo guarda).

4. Instale el servicio de Windows:

```powershell
.\PosModerno.Agent.exe install
```

El servicio arranca solo y sobrevive a los reinicios. Para depurar en consola:

```powershell
.\PosModerno.Agent.exe --console
```

## Qué se puede ver

- **El log**: `C:\ProgramData\PosModerno\agente-lan\agente.log` (rotado).
- **El estado**: `Get-Service PosModernoAgente`.
- **El journal**: `C:\ProgramData\PosModerno\agente-lan\journal.jsonl` — el
  registro de lo que **ya se imprimió**. Es lo que impide imprimir dos veces
  el mismo ticket si el equipo se reinicia entre escribir el papel y avisar al
  servidor.

## Problemas frecuentes

| Síntoma | Qué significa |
|---|---|
| `401` en los logs | El token fue **revocado** en el servidor. El agente **para**: hay que volver a registrarlo (el registro **reemplaza** la fila y entrega un token nuevo). |
| El servicio no imprime nada | Compruebe que el interruptor `PRINT_LAN_AGENT_ENABLED` está **encendido** en el servidor, y que la tienda del agente es la del destino de impresión. |
| La impresora no responde | Pruebe el destino: `Test-NetConnection <host> -Port <puerto>`. El agente **no** reescribe ni reintenta con otros bytes: informa del fallo. |
| «error de TLS» | El certificado del servidor no es válido **para ese nombre**. Se **no** desactiva la validación: se corrige el certificado. |

## Desarrollo

```bash
dotnet build
dotnet test
```

Las reglas del repositorio (el contrato con el servidor, las trampas del
dominio y cómo se trabaja) están en **[AGENTS.md](AGENTS.md)**.
