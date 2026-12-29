# Instalar Gestor de Reservas en un servidor

Una sola instalación sirve a todas las empresas clientes (SaaS). Los clientes entran desde el navegador; no instalan nada.

## Qué se instala

| Pieza | Qué hace |
|---|---|
| `sql` | SQL Server 2022 Express (gratis, hasta 10 GB por base). Los datos viven en el volumen `sqldata`. No se expone a internet. |
| `db-init` | Corre en cada arranque: crea la base si falta, aplica `database/schema` y `database/seed` (solo agrega lo que falta) y crea el usuario de la API, que solo lee y escribe datos. |
| `api` | La API (.NET 10). Logs en JSON con el `CorrelationId` de cada petición. Envía los avisos pendientes cada 30 segundos por correo si `SMTP_HOST` está configurado; si no, solo los anota en el log. |
| `web` | Caddy: sirve la aplicación web, pasa `/api` a la API y saca el certificado HTTPS gratis con Let's Encrypt. |
| `backup` | Respaldo completo todos los días a las 3 a. m. de Costa Rica; guarda 14 días. |

## Lo que necesita

- Un servidor virtual (VPS) con **Ubuntu 22.04 o 24.04**, procesador **x86-64** (SQL Server no corre en ARM), **4 GB de RAM**, 2 núcleos y 40 GB de disco.
- Un dominio (por ejemplo `app.midominio.com`) con un registro **A** que apunte a la IP del servidor.
- Los puertos 80 y 443 abiertos en el firewall del proveedor.

## Instalar

```bash
ssh usuario@IP-del-servidor
git clone https://github.com/EstVargas/Base-de-Datos-Gestor-de-Reservas.git
cd Base-de-Datos-Gestor-de-Reservas
sudo ./deploy/install.sh
```

El instalador pide el dominio y el correo del Super Admin, genera todas las claves en `deploy/.env` y arranca todo. Al terminar muestra la contraseña del Super Admin: guárdela y cámbiela en **Mi cuenta** después de entrar.

Abra `https://app.midominio.com`. La primera vez el certificado puede tardar un minuto.

## Operación diaria

Todos los comandos van desde la carpeta `deploy`:

| Para | Comando |
|---|---|
| Ver el estado | `sudo docker compose ps` |
| Ver los logs de la API | `sudo docker compose logs -f api` |
| Buscar un error que reportó un cliente | `sudo docker compose logs api \| grep <CorrelationId>` |
| Actualizar a la última versión de `main` | `sudo ./update.sh` |
| Reiniciar todo | `sudo docker compose restart` |
| Respaldo ahora | `sudo docker compose exec backup /bin/bash /deploy/backup.sh now` |
| Ver los respaldos | `sudo ./restore.sh` |

El `CorrelationId` está en la cabecera `X-Correlation-Id` de cada respuesta de la API, y en la bitácora.

## Respaldos

- Se guardan dentro del volumen de datos, en `/var/opt/mssql/backup`. Si el disco del servidor se daña, se pierden con él, así que **copie los respaldos fuera del servidor** con regularidad. Desde su PC:

  ```bash
  ssh usuario@IP "sudo docker compose -f ~/Base-de-Datos-Gestor-de-Reservas/deploy/docker-compose.yml exec -T sql ls -1t /var/opt/mssql/backup"
  ssh usuario@IP "cd ~/Base-de-Datos-Gestor-de-Reservas/deploy && sudo docker compose cp sql:/var/opt/mssql/backup/NOMBRE.bak /tmp/ && sudo chmod a+r /tmp/NOMBRE.bak"
  scp usuario@IP:/tmp/NOMBRE.bak .
  ```

- Cambie la hora o los días guardados con `BACKUP_HOUR_UTC` y `BACKUP_KEEP_DAYS` en `.env`, y luego `sudo docker compose up -d`.

## Restaurar

`restore.sh` **reemplaza todos los datos** de la base. Pide escribir `RESTAURAR` para seguir.

```bash
cd deploy
sudo ./restore.sh                                     # lista los respaldos del servidor
sudo ./restore.sh GestorReservas_20261208_0900.bak    # restaura uno de esos
sudo ./restore.sh /home/usuario/mi-respaldo.bak       # restaura un archivo subido con scp
```

Sirve también para pasar al servidor una base que hoy está en su PC con Windows: en SSMS haga clic derecho en la base, **Tasks > Back Up...**, suba el `.bak` con `scp` y restáurelo así.

## Configuración (`deploy/.env`)

`install.sh` lo crea a partir de `.env.example`. Nunca se sube a GitHub. Si cambia algo, aplique con `sudo docker compose up -d`.

- `SITE_ADDRESS`: el dominio. Con `:80` funciona sin dominio ni HTTPS, solo para pruebas.
- `SQL_SA_PASSWORD`: administrador de SQL Server. Solo lo usan `db-init`, `backup` y `restore.sh`.
- `APP_DB_USER` y `APP_DB_PASSWORD`: el usuario de la API, sin permiso para cambiar tablas.
- `JWT_SIGNING_KEY`: firma las sesiones. Si cambia, todos vuelven a iniciar sesión.
- `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASSWORD`, `SMTP_FROM` y `SMTP_FROM_NAME`: la cuenta de correo que envía los avisos. Sirve cualquier proveedor con SMTP. Con Gmail: `smtp.gmail.com`, puerto 587, su correo y una **contraseña de aplicación** (no la contraseña normal). Si el `.env` es de una versión anterior, agregue estas líneas a mano. Si el servidor de correo falla, cada aviso se reintenta durante 24 horas; el error queda en la columna `ErrorMessage` de la tabla `Notification`.
- `SUPERADMIN_EMAIL` y `SUPERADMIN_PASSWORD`: solo se usan si todavía no hay un Super Admin. Puede borrar la contraseña de este archivo después de la primera instalación.

## Probar en su PC con Windows

Con Docker Desktop (gratis para uso personal y empresas pequeñas):

```powershell
cd deploy
copy .env.example .env      # y complete las claves; use SITE_ADDRESS=:80
docker compose up -d --build
```

Abra `http://localhost`. Esta base es independiente de la de SSMS.
