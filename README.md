# TabletDisplay

**Use your Android tablet as a second monitor — plug and play.**

Streams any Windows monitor to an Android tablet over **WiFi** or **USB**, with touch input, monitor switching, and hardware-accelerated H.264 encoding.

---

## Features

- **Zero-config WiFi** — auto-discovers the server on the local network, no IP entry needed
- **USB (ADB)** — plug in the tablet and it connects automatically, no commands required
- **Touch input** — tap and scroll on the tablet control the PC
- **Monitor switcher** — choose which monitor to mirror from the Android app
- **Monitor renaming** — give your monitors friendly names from the server UI
- **Hardware encoding** — NVENC, QuickSync, or software fallback (auto-detected)
- **Low latency** — targets <30ms over USB
- **Android 5.0+** — works on old tablets too
- **Windows installer** — one `.exe` installs everything, including ADB tools and the APK

---

## Installation

### Windows (server)

Run **`TabletDisplay_Setup.exe`** — it installs the server, ADB tools, and copies the Android APK to the install folder. No additional software needed.

After installation, launch **TabletDisplay** from the Start menu or desktop shortcut. It runs in the system tray.

### Android (client)

Install **`TabletDisplay.apk`** from the install folder (default: `C:\Program Files\TabletDisplay\TabletDisplay.apk`).

Transfer it to the tablet via USB, email, or any file sharing method, then install it (you may need to allow "Install from unknown sources" in Android settings).

---

## Connecting

### WiFi

1. Make sure the PC and tablet are on the **same WiFi network**
2. Open **TabletDisplay** on the tablet
3. Tap **WiFi** — it finds the server automatically

> If the PC is connected by Ethernet to the same router, discovery still works.

### USB

1. Enable **USB Debugging** on the tablet:
   - Settings → About tablet → tap **Build number** 7 times
   - Settings → Developer options → **USB debugging: ON**
2. Connect the tablet to the PC with a USB cable
3. Accept the "Allow USB debugging?" dialog on the tablet
4. Open **TabletDisplay** on the tablet and tap **USB**

The server auto-detects the tablet and sets up the connection — no `adb` commands needed.

---

## Server UI

| Control | Description |
|---|---|
| Monitor dropdown | Select which monitor to stream |
| ✏ (rename button) | Give the selected monitor a custom name |
| Quality dropdown | Bitrate: Low / Medium / High / Ultra |
| FPS slider | Target frame rate |
| Resolution fields | Width × Height |

Settings are saved automatically and restored on next launch.

---

## Architecture

```
Windows PC                                   Android Tablet
──────────────────────────────               ──────────────────────────
DxgiCapture → Encoder → TcpVideoStreamer ──TCP──► TcpVideoReceiver → H264Decoder → SurfaceView
              AdbWatcher (USB auto-reverse)         TouchSender ──────────────────────────────►
              UdpDiscoveryBeacon (WiFi)    ◄──UDP── discoverServer()
              TcpControlChannel            ◄──TCP── TcpControlChannel (monitor switch, touch)
```

- **Capture**: DXGI Desktop Duplication (non-blocking, 0ms timeout)
- **Encoding**: NVENC → QuickSync → x264 software (auto-detected at startup)
- **Transport**: TCP for video and control; UDP for WiFi discovery
- **Timer resolution**: `timeBeginPeriod(1)` for accurate frame pacing

---

## Troubleshooting

**WiFi: "Server not found"**
- Confirm PC and tablet are on the same network
- Windows Firewall rules are added automatically on first launch (requires admin)
- If firewall was already blocking, restart the server once as admin

**USB: tablet not detected**
- Accept the "Allow USB debugging?" popup on the tablet
- Try a different USB cable (data cable, not charge-only)
- Try a different USB port on the PC

**Black screen / no video**
- Check that the server is running (system tray icon)
- Try switching monitor from the Android app (🖥 button)

**High latency**
- Switch to USB instead of WiFi
- Lower resolution or bitrate in the server UI
- Switch encoder to NVENC or QuickSync if available

**App won't install (Android)**
- Enable "Install from unknown sources" or "Install unknown apps" in Android settings

---

## Requirements

- **Windows**: 10 or 11 (64-bit), Windows 10 1809 (build 17763) or newer
- **Android**: 5.0 (API 21) or higher
- **Connection**: USB cable or WiFi (same network)

---

## License

Copyright © 2025 Pablo Gianfortone. All rights reserved.
Redistribution, resale, or repackaging is prohibited without explicit written permission.

---
---

# TabletDisplay (Español)

**Usá tu tablet Android como segundo monitor — enchufás y listo.**

Transmite cualquier monitor de Windows a una tablet Android por **WiFi** o **USB**, con entrada táctil, cambio de monitor y codificación H.264 acelerada por hardware.

---

## Características

- **WiFi sin configuración** — detecta el servidor automáticamente en la red local, sin ingresar IPs
- **USB (ADB)** — enchufás la tablet y se conecta sola, sin comandos
- **Entrada táctil** — tocás y hacés scroll en la tablet y controla la PC
- **Cambio de monitor** — elegís qué monitor mostrar desde la app Android
- **Renombrar monitores** — ponele nombres personalizados a los monitores desde la interfaz del servidor
- **Codificación por hardware** — NVENC, QuickSync o software (detección automática)
- **Baja latencia** — objetivo <30ms por USB
- **Android 5.0+** — funciona en tablets viejas también
- **Instalador Windows** — un `.exe` instala todo, incluyendo ADB y el APK

---

## Instalación

### Windows (servidor)

Ejecutá **`TabletDisplay_Setup.exe`** — instala el servidor, las herramientas ADB y copia el APK de Android a la carpeta de instalación. No necesitás instalar nada más.

Al terminar, abrí **TabletDisplay** desde el menú Inicio o el acceso directo del escritorio. Se ejecuta en la barra de tareas.

### Android (cliente)

Instalá **`TabletDisplay.apk`** desde la carpeta de instalación (por defecto: `C:\Program Files\TabletDisplay\TabletDisplay.apk`).

Pasalo a la tablet por USB, correo o cualquier método, e instalalo (puede que necesites activar "Instalar desde fuentes desconocidas" en los ajustes del Android).

---

## Cómo conectarse

### WiFi

1. Asegurate de que la PC y la tablet estén en la **misma red WiFi**
2. Abrí **TabletDisplay** en la tablet
3. Tocá **WiFi** — encuentra el servidor automáticamente

> Si la PC está conectada por cable Ethernet al mismo router, la detección igual funciona.

### USB

1. Activá **Depuración USB** en la tablet:
   - Configuración → Acerca del dispositivo → tocá **Número de compilación** 7 veces
   - Configuración → Opciones de desarrollador → **Depuración USB: activada**
2. Conectá la tablet a la PC con un cable USB
3. Aceptá el cuadro "¿Permitir depuración USB?" en la tablet
4. Abrí **TabletDisplay** en la tablet y tocá **USB**

El servidor detecta la tablet y configura la conexión automáticamente, sin comandos `adb`.

---

## Interfaz del servidor

| Control | Descripción |
|---|---|
| Lista de monitores | Elegís qué monitor transmitir |
| ✏ (renombrar) | Ponele un nombre personalizado al monitor seleccionado |
| Lista de calidad | Bitrate: Baja / Media / Alta / Ultra |
| Slider FPS | Cuadros por segundo objetivo |
| Campos de resolución | Ancho × Alto |

La configuración se guarda automáticamente y se restaura al iniciar.

---

## Solución de problemas

**WiFi: "No se encontró el servidor"**
- Verificá que la PC y la tablet estén en la misma red
- Las reglas del firewall de Windows se agregan automáticamente al primer inicio (requiere admin)
- Si el firewall ya bloqueaba, reiniciá el servidor una vez como administrador

**USB: la tablet no se detecta**
- Aceptá el cuadro "¿Permitir depuración USB?" en la tablet
- Probá con otro cable USB (que sea de datos, no solo de carga)
- Probá con otro puerto USB de la PC

**Pantalla en negro / sin video**
- Verificá que el servidor esté corriendo (ícono en la barra de tareas)
- Probá cambiar de monitor desde la app Android (botón 🖥)

**Alta latencia**
- Usá USB en vez de WiFi
- Bajá la resolución o el bitrate desde la interfaz del servidor
- Cambiá el codificador a NVENC o QuickSync si están disponibles

**La app no instala (Android)**
- Activá "Instalar aplicaciones de fuentes desconocidas" o "Instalar apps desconocidas" en los ajustes de Android

---

## Requisitos

- **Windows**: 10 u 11 (64 bits), build 17763 o superior
- **Android**: 5.0 (API 21) o superior
- **Conexión**: cable USB o WiFi (misma red)

---

## Licencia

Copyright © 2025 Pablo Gianfortone. Todos los derechos reservados.
Queda prohibida la redistribución, reventa o reempaquetado sin autorización expresa por escrito.
