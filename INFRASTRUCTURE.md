# CeroBase — Documentación de Infraestructura

> **Nota:** este repositorio es público. Los identificadores reales de la infraestructura (host de Azure, grupo de recursos, plan, cuenta de Cloudflare, sufijos de secretos) se sustituyeron por marcadores con el formato `<nombre>`. Los valores reales se consultan en los portales de Azure y Cloudflare, y no deben agregarse a este documento.

## 1. Descripción General

**CeroBase** es una aplicación web de finanzas personales (presupuesto mensual, seguimiento de ingresos y gastos, y metas de ahorro) accesible en **[https://cerobase.com](https://cerobase.com)**.

* **Repositorio:** `https://github.com/<owner>/<repo>` (público, rama principal `main`)
* **Nota de nomenclatura (legacy):** El proyecto inició bajo el nombre **Fintrack**, pero se renombró a **CeroBase** porque el dominio de Fintrack ya estaba ocupado. Por esta razón, la solución `.sln`, los proyectos `.NET`, el Web App de Azure, el flujo de GitHub Actions y la conexión antigua en Cloudflare (`<owner>/<nombre-anterior-del-repo>`) aún conservan referencias históricas.

---

## 2. Arquitectura de Alto Nivel

El tráfico entra por **Cloudflare**, que actúa como DNS, alojamiento del frontend (SPA en Vue.js) y *reverse proxy* hacia el backend en **Azure App Service** (para usar dominio personalizado sin pagar un plan superior de Azure y ocultar la URL `.azurewebsites.net` en las peticiones del navegador). La base de datos **PostgreSQL** reside en **Supabase**.

```text
Usuario (navegador)
        │
        ▼
  [https://cerobase.com](https://cerobase.com)
        │
        ▼
Cloudflare Worker: cerobase-proxy  (Ruta: [cerobase.com/](https://cerobase.com/)*)
   ├── /api/*, /login, /register,
   │   /forgotPassword, /resetPassword,
   │   /connect/*, /.well-known/*, /mcp ─► Azure App Service (Fintrack)
   │                                  <app-service-host>.azurewebsites.net
   │                                         │
   │                                         ▼
   │                                  PostgreSQL (Supabase)
   │
   └── Resto de rutas ─────────────► Cloudflare Worker: cerobase (SPA Vue.js)
```

---

## 3. Componentes de Infraestructura

### 3.1 Cloudflare (Frontend, DNS y Proxy)

#### Worker: `cerobase` (Frontend SPA)
* **Tecnología:** Vue.js (SPA)
* **Dominio personalizado:** `cerobase.com`
* **Dominio por defecto:** `cerobase.<cloudflare-account>.workers.dev`
* **Repositorio vinculado:** `<owner>/<nombre-anterior-del-repo>` *(nombre previo del repo)*
* **Variables de entorno (Builds):**
  * `VITE_API_BASE_URL` = `/` *(permite realizar llamadas relativas al mismo origen sin exponer la URL de Azure)*
* **Observabilidad:**
  * Workers Logs: **Enabled**
  * Workers Traces: **Disabled**
* **Bindings:** Ninguno (`0`)

#### Worker: `cerobase-proxy` (Reverse Proxy)
* **Ruta asignada:** `cerobase.com/*` (zona `cerobase.com`)
* **Dominio de Worker:** `cerobase-proxy.<cloudflare-account>.workers.dev` (producción habilitada; preview deshabilitado)
* **Trigger events:** Sin Cron triggers ni Queues configuradas
* **Código del Worker:**

```javascript
export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    const AZURE_HOST = "<app-service-host>.azurewebsites.net";

    const path = url.pathname;

    // Prefijos que atiende el backend (ASP.NET Core en Azure)
    const BACKEND_PREFIXES = [
      '/api/',           // API REST
      '/login',          // Identity: inicio de sesión (cookie)
      '/register',       // Identity: registro
      '/forgotPassword', // Identity: solicitar código de restablecimiento
      '/resetPassword',  // Identity: restablecer contraseña
      '/connect/',       // OAuth 2.1: authorize, token, revoke
      '/.well-known/',   // OAuth/OIDC: metadatos y llaves públicas
      '/mcp/'            // Servidor MCP (fase futura)
    ];

    if (path === '/mcp' || BACKEND_PREFIXES.some(prefix => path.startsWith(prefix))) {
      
      const newUrl = new URL(request.url);
      newUrl.hostname = AZURE_HOST;
      
      const modifiedRequest = new Request(newUrl, {
        method: request.method,
        headers: request.headers,
        body: request.body,
        redirect: 'manual'
      });

      return fetch(modifiedRequest);
    }

    // Otherwise, serve your frontend (already on cerobase.com)
    return fetch(request);
  }
}
```

> **Estado:** el código anterior es la versión **propuesta** para habilitar OAuth 2.1. Debe desplegarse en Cloudflare **antes** de hacer merge de la rama OAuth a `main`. La versión previa solo reenviaba `/api/`, `/login` y `/register`.
>
> **Nota:** el cliente llama a `/forgotPassword` y `/resetPassword` (`usePasswordReset.ts`), rutas que la versión previa del Worker no reenviaba. Se incluyen aquí; conviene verificar el restablecimiento de contraseña en producción tras el despliegue.

---

### 3.2 Microsoft Azure (Backend API y Host Empaquetado)

La aplicación ASP.NET Core se compila y despliega como un solo aplicativo en Azure (que históricamente incluía cliente y servidor), aunque el tráfico público entra a través de Cloudflare.

* **Resource Group:** `<resource-group>`
* **App Service Plan:** `<app-service-plan>`
* **Web App (Producción):** `Fintrack`
  * **Host por defecto:** `<app-service-host>.azurewebsites.net`
  * **Región:** `<región de Azure>`
  * **Motivo de uso de proxy:** El plan Free de Azure no permitía configurar custom DNS.
* **Recursos adicionales presentes en la suscripción (uso pendiente de confirmar):**
  * `<recurso-sin-uso-1>`
  * `cerobase`

---

### 3.3 Base de Datos

* **Motor:** PostgreSQL
* **Proveedor:** Supabase (externo a Azure)

---

### 3.4 Autenticación y OAuth 2.1

El backend admite dos mecanismos de autenticación en paralelo:

| Consumidor | Mecanismo | Detalle |
|------------|-----------|---------|
| SPA (`cerobase.com`) | Cookie de sesión (ASP.NET Core Identity) | Es *first-party*: el navegador solo habla con `cerobase.com` gracias al proxy. |
| Servidor MCP y clientes de terceros | OAuth 2.1 (OpenIddict) | *Authorization code* + PKCE y *refresh tokens* rotativos. No se permiten los flujos *implicit* ni *password*. |

* **Endpoints:** `/connect/authorize`, `/connect/token`, `/connect/revoke`, y metadatos en `/.well-known/openid-configuration`.
* **Selección de esquema:** una petición con `Authorization: Bearer …` se valida como token OAuth; cualquier otra usa la cookie.
* **Scopes:** usan los mismos nombres que los permisos de la API (`budgets:read`, `expenses:write`, etc.). Un token nunca otorga más que la intersección entre los permisos del rol del usuario y los scopes concedidos.
* **Tablas:** `OpenIddictApplications`, `OpenIddictAuthorizations`, `OpenIddictScopes` y `OpenIddictTokens` en el esquema `identity` (migración `AddOpenIddict`, aplicada automáticamente al iniciar).
* **Clientes:** la aplicación no registra ningún cliente OAuth por defecto.
* **Consentimiento:** los clientes de terceros requieren aprobación del usuario en `/auth/consent`. La aprobación se guarda como una autorización permanente por usuario, cliente y scopes; si el cliente pide scopes adicionales, se vuelve a preguntar. La API de consentimiento (`/api/v1/oauth/consent`) solo acepta la cookie de sesión, nunca un token OAuth.
* **`returnUrl`:** la SPA solo lo respeta cuando apunta a `/connect/authorize` en su mismo origen; cualquier otro valor se ignora.

#### Flujo de autorización (a través del proxy)

```text
Cliente OAuth ──► https://cerobase.com/connect/authorize ──► Worker ──► Azure
                        │
                        ├─ sin sesión ──────────► 302 a /auth/login?returnUrl=https://cerobase.com/connect/authorize?… (SPA)
                        ├─ sin consentimiento ──► 302 a /auth/consent?returnUrl=… (SPA)
                        │                          ├─ "Permitir acceso": POST /api/v1/oauth/consent y regreso a returnUrl
                        │                          └─ "No permitir": regreso a returnUrl&consent=denied (el cliente recibe access_denied)
                        └─ con sesión y consentimiento ──► 302 a redirect_uri?code=…
Cliente OAuth ──► https://cerobase.com/connect/token (code + code_verifier) ──► access_token + refresh_token
Cliente OAuth ──► https://cerobase.com/api/… con Authorization: Bearer <access_token>
```

#### Configuración requerida en Azure App Service (Application Settings)

El Worker reescribe el host, por lo que el backend ve `…azurewebsites.net` y no `cerobase.com`. Además, el plan actual no permite usar el almacén de certificados, así que los certificados se cargan desde la configuración.

| Setting | Valor | Obligatorio |
|---------|-------|-------------|
| `OAuth__Issuer` | `https://cerobase.com/` | Sí (por el proxy) |
| `OAuth__SigningCertificate` | PFX de firma en base64 | Sí |
| `OAuth__SigningCertificatePassword` | Contraseña del PFX de firma | Si el PFX la tiene |
| `OAuth__EncryptionCertificate` | PFX de cifrado en base64 | Sí |
| `OAuth__EncryptionCertificatePassword` | Contraseña del PFX de cifrado | Si el PFX la tiene |
| `OAuth__LoginUrl` | Por defecto `/auth/login` | No |
| `OAuth__ConsentUrl` | Por defecto `/auth/consent` | No |
| `OAuth__RegistrationsPerHour` | Por defecto `30` (registros de clientes OAuth por hora, para todo el servidor) | No |

> **Importante:** fuera de `Development`, la aplicación **no inicia** si faltan los certificados o no se pueden leer. Es intencional: con llaves temporales, cada reinicio invalidaría todos los tokens emitidos.
>
> Los valores de los certificados y sus contraseñas son secretos: se configuran únicamente en el portal de Azure. No deben subirse al repositorio ni compartirse por chat o correo.

#### Generación de los certificados (PowerShell, en la máquina local)

```powershell
# Firma
$sign = New-SelfSignedCertificate -Subject "CN=CeroBase OAuth Signing" `
  -CertStoreLocation Cert:\CurrentUser\My -KeyAlgorithm RSA -KeyLength 2048 `
  -KeyUsage DigitalSignature -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(2)

# Cifrado
$enc = New-SelfSignedCertificate -Subject "CN=CeroBase OAuth Encryption" `
  -CertStoreLocation Cert:\CurrentUser\My -KeyAlgorithm RSA -KeyLength 2048 `
  -KeyUsage KeyEncipherment -KeyExportPolicy Exportable -NotAfter (Get-Date).AddYears(2)

# Exportar a PFX y convertir a base64 (se solicita la contraseña de forma interactiva)
$pwd = Read-Host -AsSecureString "Contraseña del PFX"
Export-PfxCertificate -Cert $sign -FilePath .\oauth-signing.pfx -Password $pwd
Export-PfxCertificate -Cert $enc  -FilePath .\oauth-encryption.pfx -Password $pwd
[Convert]::ToBase64String([IO.File]::ReadAllBytes(".\oauth-signing.pfx"))    | Set-Clipboard   # pegar en OAuth__SigningCertificate
[Convert]::ToBase64String([IO.File]::ReadAllBytes(".\oauth-encryption.pfx")) | Set-Clipboard   # pegar en OAuth__EncryptionCertificate
```

Después de configurar Azure, eliminar los archivos `.pfx` locales o guardarlos en un gestor de secretos. Los certificados vencen a los 2 años; al renovarlos, los tokens emitidos con los anteriores dejan de ser válidos.

#### Orden seguro de despliegue

Un `push` a `main` despliega a producción y ejecuta la migración en Supabase. Por eso:

1. Configurar en Azure los *Application Settings* de la tabla anterior.
2. Desplegar en Cloudflare la versión actualizada de `cerobase-proxy`.
3. Hacer merge de la rama a `main`.
4. Verificar: `https://cerobase.com/.well-known/openid-configuration` debe responder con `"issuer": "https://cerobase.com/"`, y el inicio de sesión de la SPA debe seguir funcionando.
5. Verificar el servidor MCP: `https://cerobase.com/.well-known/oauth-protected-resource/mcp` debe responder con `"resource": "https://cerobase.com/mcp"`, y un `POST` a `https://cerobase.com/mcp` sin token debe responder `401` con el encabezado `WWW-Authenticate`.

**Plan de reversa:** revertir el merge en `main` (redeploy automático). Las cuatro tablas `OpenIddict*` pueden quedar sin uso o eliminarse con el `Down` de la migración. Los cambios del Worker y los *settings* de Azure son inocuos para la versión anterior.

---

### 3.5 Servidor MCP

El backend expone un servidor **MCP** (Model Context Protocol) en `/mcp` para que asistentes de IA consulten las finanzas del usuario con su autorización.

* **Transporte:** Streamable HTTP, sin estado (no requiere afinidad de sesión detrás del proxy).
* **SDK:** `ModelContextProtocol.AspNetCore` **2.4.1**. Es la última versión compatible con .NET 8; las versiones 2.5.0 y posteriores requieren .NET 10, y la 2.4.x ya no recibe mantenimiento.
* **Autenticación:** solo acepta tokens OAuth emitidos para el recurso `https://cerobase.com/mcp` (parámetro `resource`, RFC 8707). No acepta la cookie de sesión ni tokens emitidos solo para la API. A la inversa, un token emitido para el MCP no sirve en la API REST (`401`): un cliente MCP solo puede hacer lo que ofrecen las herramientas.
* **Descubrimiento:** `/.well-known/oauth-protected-resource/mcp` (RFC 9728) indica el servidor de autorización; `/.well-known/oauth-authorization-server` publica sus endpoints.
* **Herramientas:**

| Herramienta | Tipo | Qué hace | Scopes requeridos |
|-------------|------|----------|-------------------|
| `list_budgets` | Lectura | Presupuestos de un mes | `budgets:read` |
| `list_transactions` | Lectura | Gastos e ingresos de un mes | `expenses:read`, `incomes:read` |
| `get_dashboard_summary` | Lectura | Resumen financiero | `budgets:read`, `expenses:read`, `incomes:read` |
| `list_expense_categories` | Lectura | Categorías de gasto | `categories:read` |
| `list_income_categories` | Lectura | Categorías de ingreso | `incomes:read` |
| `create_expense` | Escritura | Registra un gasto (un solo ítem) | `expenses:write` |
| `create_income` | Escritura | Registra un ingreso (no recurrente) | `incomes:write` |

Un cliente solo ve y puede invocar las herramientas cuyos scopes le fueron concedidos. Las herramientas de escritura únicamente **crean** registros (no editan ni eliminan) y validan monto, fecha, textos y que la categoría esté disponible para el usuario.

#### Registro dinámico de clientes

Los clientes MCP obtienen su `client_id` registrándose en `POST /connect/register` (RFC 7591). El endpoint es anónimo por diseño, por lo que aplica estas restricciones:

* Todo cliente registrado es **público** (sin secreto, PKCE obligatorio) y requiere **consentimiento** del usuario.
* Solo puede recibir los scopes de la tabla anterior (lectura, más `expenses:write` e `incomes:write`), sin importar lo que solicite. Nunca scopes de eliminación ni de presupuestos o categorías en escritura.
* URIs de redirección: `https`, `http` únicamente en loopback (`localhost`, `127.0.0.1`), o esquemas privados de aplicaciones nativas. Se rechazan `javascript:`, `data:`, `file:` y similares.
* Límite global de registros por hora (`OAuth__RegistrationsPerHour`); al excederlo responde `429`.

> **Pendientes conocidos:** la revisión más reciente de la especificación MCP marca el registro dinámico como obsoleto y recomienda *Client ID Metadata Documents*, que aún no está implementado. Los clientes registrados no se depuran automáticamente; quedan marcados con la propiedad `registration = dynamic` en `OpenIddictApplications` para poder identificarlos.

---

## 4. Estructura de la Solución (.NET 8)

Solución `Fintrack.sln` compuesta por 4 proyectos:

* `Fintrack.Client` — Frontend SPA (Vue.js)
* `Fintrack.Server` — API backend ASP.NET Core (proyecto de inicio / despliegue)
* `Fintrack.Tests` — Pruebas unitarias
* `Fintrack.IntegrationTests` — Pruebas de integración

En el repositorio también existen carpetas de automatización y soporte: `.github/workflows`, `.playwright-cli`, `.agent/skills`, `.agents/skills`, `.claude/skills`, `.gemini`.

---

## 5. CI/CD (GitHub Actions)

* **Workflow:** `.github/workflows/main_fintrack.yml`
* **Nombre:** `Build and deploy ASP.Net Core app to Azure Web App - Fintrack`
* **Triggers:** `push` a `main` y ejecución manual (`workflow_dispatch`)
* **Runner:** `windows-latest`

### Job `build`
1. Checkout del código (`actions/checkout@v4`).
2. Configuración de .NET `8.x` (`actions/setup-dotnet@v4`).
3. Compilación: `dotnet build ./Fintrack.sln --configuration Release`.
4. Publicación: `dotnet publish ./Fintrack.Server/Fintrack.Server.csproj -c Release -o "${{env.DOTNET_ROOT}}/myapp"`.
5. Subida del artefacto `.net-app` (`actions/upload-artifact@v4`).

### Job `deploy` (`needs: build`)
1. Descarga del artefacto `.net-app` (`actions/download-artifact@v4`).
2. Autenticación OIDC en Azure (`azure/login@v2`, `id-token: write`) mediante secretos:
   * `AZUREAPPSERVICE_CLIENTID_<sufijo>`
   * `AZUREAPPSERVICE_TENANTID_<sufijo>`
   * `AZUREAPPSERVICE_SUBSCRIPTIONID_<sufijo>`
3. Pasos de diagnóstico en PowerShell (`az account show`, `az account list --all -o table`, `az ad sp show`).
4. Despliegue a Azure Web App `Fintrack` (slot `Production`) con `azure/webapps-deploy@v3`.

### Pruebas en pull requests

* **Workflow:** `.github/workflows/pull_request_tests.yml`
* **Nombre:** `Pull request tests`
* **Triggers:** `pull_request` hacia `main` y ejecución manual (`workflow_dispatch`)
* **Flujo de ramas:** las ramas de trabajo se fusionan directamente en `main` (no existe rama `develop`). Como cada merge a `main` despliega a producción, este workflow es la verificación previa.

| Job | Runner | Qué ejecuta |
|-----|--------|-------------|
| `backend` | `windows-latest` | Pruebas unitarias (`Fintrack.Tests`) y de integración (`Fintrack.IntegrationTests`, con SQLite en memoria) |
| `client` | `ubuntu-latest` | `npm ci`, lint sin modificar archivos (`npm run lint:check`), verificación de tipos (`npm run type-check`) y pruebas (`vitest`) |

El job `backend` usa Windows porque `Fintrack.Server.csproj` referencia el proyecto del cliente con una ruta cuya capitalización no coincide con la carpeta, lo cual solo se resuelve en un sistema de archivos que no distingue mayúsculas.

> Para que las pruebas **bloqueen** el merge, hay que marcarlas como obligatorias en GitHub: **Settings → Branches → regla de protección para `main` → Require status checks to pass**, y seleccionar `Backend tests` y `Client tests`. Sin esa regla, el workflow informa el resultado pero no impide fusionar.

---

## 6. Observaciones Técnicas y Pendientes por Verificar

* **YAML duplicado en `main_fintrack.yml`:** Dentro del job `deploy` hay una segunda clave `steps:` después del primer `Login to Azure` (junto con `Login to Azure (diagnostic)` y `package: .` en lugar de la ruta del artefacto descargado). Conviene limpiarlo y consolidar un único bloque `steps:`.
* **Recursos sin uso claro en Azure:** Revisar si `<recurso-sin-uso-1>` y el recurso `cerobase` dentro de Azure siguen siendo necesarios o pueden eliminarse para mantener limpia la suscripción.
* **Referencia de repo en Cloudflare:** Verificar si el Worker `cerobase` sigue conectado al nombre antiguo `<owner>/<nombre-anterior-del-repo>` o actualizar la referencia a `<owner>/<repo>`.
* **Pendientes de documentar (opcional):**
  * Región, modo de conexión (directo vs. *connection pooling*) y uso de RLS en Supabase.
  * Configuración de registros DNS y modo SSL/TLS en Cloudflare.
  * Variables de entorno y secretos configurados directamente en Azure App Service (cadena de conexión, claves externas, etc.).
