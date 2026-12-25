[Orbita](../README.md) · Español · Windows x64 · SE2 4.1.1.97

# Guía del jugador

## Instalación e inicio

Para un jugador en Windows. Cierra el juego y el cargador. Descomprime la versión, copia la carpeta del complemento al directorio indicado y activa Orbita.dll en SE2 Plugin Loader. Carga un mundo y abre la dirección en el navegador del mismo equipo.

```text
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\Orbita.dll
%APPDATA%\SpaceEngineers2\PluginLoader\Plugins\se2-orbita\plugin.json
```

[http://127.0.0.1:18742/](http://127.0.0.1:18742/)

**Ajustes** → **Idioma del mapa** → **Idioma del juego**

## Mapa y prospección

Arrastra para girar, mantén Mayús al arrastrar para desplazar el mapa y usa la rueda para acercarte. Selecciona un objeto para ver su ficha, añadir un marcador GPS al juego o trazar una ruta. La hora de llegada es aproximada. El mapa no pilota la nave.

**Ajustes** → **Zonas de gravedad de los planetas**

| Tecla | Acción |
|---|---|
| `1` | Objetos |
| `2` | Favoritos |
| `3` | Exploración |
| `4` | Navegación |
| `5` | Táctica |
| `J` | Registro de exploración |
| `L` | Flota |
| `K` | Almacén y logística |
| `B` | Favoritos |
| `/` | Buscar |
| `F` | Mostrar todos los objetos |
| `Space` | Para el jugador |
| `,` | Ajustes |

### Exploración

Acerca un detector de minerales encendido al asteroide. Selecciona el asteroide para dar prioridad a las celdas accesibles. Compara la profundidad y las reservas con el mapa de calor. Una zona vacía puede estar sin explorar. Tras perforar, deja al menos cinco minutos entre mediciones.

## Radar y radio

Ajusta el modo y el alcance desde el terminal de la antena. El radar pasivo ahorra energía y el activo detecta objetivos pequeños. La guerra electrónica reduce la visibilidad. Si un puesto no informa, revisa la alimentación, la emisión y los enlaces hasta tu posición. Los contactos perdidos muestran la última posición conocida.

Las armas y el botín se identifican a 1 km o menos del jugador. El radar activo también los identifica alrededor de la antena en un radio igual a la mitad del alcance configurado, con un mínimo de 1 km. Con un alcance de 10 km, el radar activo identifica objetivos hasta a 5 km de la antena. El radar pasivo no amplía el alcance de identificación.

Selecciona una nave perdida para ver su posición estimada. El círculo discontinuo solo aparece si tenía energía y se movía al menos a 0,1 m/s en el último contacto. Las estructuras de cinco bloques o menos no se guardan al perder el contacto. El marcador desaparece al confirmarse la destrucción.

- Solo antena · Radar pasivo · Radar activo · Guerra electrónica
- Activar transmisión
- **Admin** → **Ajustes** → **Exigir enlace de radio**

## Flota y avisos

Vigila las baterías, los gases, los daños y la munición de tus naves. Busca carga y compara las existencias con el plano. Las reglas solo envían avisos. En modo normal las antenas son de solo lectura en el mapa.

## Administración

La confirmación afecta a todas las pestañas. Guarda una copia del mundo antes de editarlo. Comprueba el número, la distancia y la cantidad de bloques antes de eliminar una nave. Se perderá toda la carga. La limpieza colectiva excluye las estructuras con dueño. Desactiva el modo al terminar.

**Admin** → **Administración** → **Eliminar nave**

## Diagnóstico y datos

Si falla la página, revisa la versión del juego, el cargador y el registro. Tras actualizar, reinicia SE2 y recarga la página. No expongas el puerto local. Para hacer una copia, cierra el juego y copia la carpeta inferior. Las preferencias y los favoritos se guardan en el navegador. Desactiva el complemento en el cargador.

```text
%APPDATA%\SpaceEngineers2\Orbita\
%APPDATA%\SpaceEngineers2\Orbita\map.log
```

## Compilación desde el código fuente

PowerShell 7 · .NET SDK 9 · [Orbita.csproj](../Orbita.csproj)

```powershell
$env:SE2Bin = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
./Build.ps1
./Test.ps1
./Package.ps1
```
