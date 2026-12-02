# 🚀 Smart API Gateway

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-13-239120?style=for-the-badge&logo=csharp&logoColor=white)
![YARP](https://img.shields.io/badge/Proxy-YARP-0078D4?style=for-the-badge&logo=microsoft&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-Distributed_Rate_Limiting-DC382D?style=for-the-badge&logo=redis&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-EF_Core-4169E1?style=for-the-badge&logo=postgresql&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?style=for-the-badge&logo=docker&logoColor=white)

Un **API Gateway inteligente** construido con **.NET 10** y **YARP (Yet Another Reverse Proxy)**, diseñado para actuar como punto de entrada único frente a múltiples microservicios backend, validar credenciales y planes en **PostgreSQL**, controlar picos de tráfico con **Redis** mediante scripts Lua atómicos y proteger las APIs contra sobrecargas.

---

## 🎯 El problema que resuelve

En arquitecturas distribuidas, exponer microservicios directamente al exterior complica la seguridad, el control de tráfico y la observabilidad. Un solo cliente puede enviar miles de solicitudes por minuto y degradar todo el sistema.

**Smart API Gateway** se ubica entre los clientes y los servicios internos para:
- **Centralizar el enrutamiento** con transformación de rutas basada en configuración (`YARP`).
- **Validar y normalizar credenciales** mediante autenticación por cabecera `X-Api-Key` (presencia, longitud máxima de 128 caracteres, ausencia de caracteres de control, existencia y estado activo en **PostgreSQL**).
- **Proteger los servicios** aplicando límites dinámicos por plan (*Free*, *Pro*, *Enterprise*) con ventanas de tiempo por minuto en UTC (`yyyyMMddHHmm`).
- **Garantizar atomicidad y resiliencia** ejecutando `INCR` + `EXPIRE` en un solo script Lua en **Redis**, devolviendo `429 Too Many Requests` (`Retry-After`) al superar el límite y `503 Service Unavailable` si Redis falla (`RedisException`).
- **Escalar horizontalmente** compartiendo contadores de tráfico entre múltiples instancias del Gateway usando **Redis**.

---

## 🏗️ Arquitectura

```mermaid
flowchart LR
    Client[Client Applications] -->|HTTP + X-Api-Key| GW

    subgraph GW[Smart API Gateway - .NET 10 + YARP]
        RL[RateLimitMiddleware<br/>Auth + Plan Check + Lua Rate Limit] --> Proxy[Reverse Proxy & Routing - YARP]
    end

    RL <-->|Lua Script INCR/EXPIRE| Redis[(Redis<br/>Distributed Counters)]
    RL -->|EF Core / DbContextFactory| PG[(PostgreSQL<br/>ApiKeys & Plans)]

    Proxy -->|http://localhost:5101| Products[Products.Api]
    Proxy -->|Planned| Users[Users.Api]
```

---

## ⚙️ Flujo de `RateLimitMiddleware`

1. **Validación de cabecera `X-Api-Key`:** verifica que la cabecera exista y que su valor no esté vacío ni compuesto solo por espacios en blanco. Si falta, responde `401 Unauthorized` (`Missing X-Api-Key header`).
2. **Normalización y filtro de formato:** aplica `.Trim()` al valor recibido y rechaza claves con longitud mayor a `128` caracteres o que contengan caracteres de control (`char.IsControl`). Si falla, responde `401 Unauthorized` (`Invalid API Key format`) antes de tocar PostgreSQL o Redis.
3. **Consulta en PostgreSQL (`IDbContextFactory<GatewayDbContext>`):** abre un contexto con `await using`, consulta con `.AsNoTracking()` y `.Include(k => k.Plan)` buscando la clave activa (`k.Key == apiKeyValue && k.IsActive`).
   - Si no existe o está inactiva (`apiKeyRecord is null`): responde `401 Unauthorized` (`Invalid or inactive API Key`).
   - Si no tiene plan asociado (`apiKeyRecord.Plan is null`): responde `403 Forbidden` (`API Key is not associated with a plan`).
4. **Normalización del cliente:** toma `apiKeyRecord.ClientName?.Trim() ?? string.Empty` y, si queda vacío o en blanco, asigna `"Unknown Client"`.
5. **Conteo atómico en Redis con Lua:** calcula `windowId` en UTC (`yyyyMMddHHmm`), arma la clave `rate:{apiKeyValue}:{windowId}` y ejecuta `RateLimitLuaScript` mediante `ScriptEvaluateAsync` pasando `redisKey` (`KEYS[1]`) y `60` segundos (`ARGV[1]`):

```lua
local count = redis.call("INCR", KEYS[1])
if count == 1 then
    redis.call("EXPIRE", KEYS[1], tonumber(ARGV[1]))
end
return count
```

6. **Resiliencia ante fallos de Redis:** si se lanza `RedisException`, registra el error con `_logger.LogError(...)` y responde `503 Service Unavailable` (`Rate limiter temporarily unavailable`).
7. **Cabeceras de respuesta (`OnStarting`):** adjunta antes de enviar la respuesta:
   - `X-RateLimit-Limit`: límite por minuto del plan.
   - `X-RateLimit-Remaining`: peticiones restantes (`Math.Max(0, maxRequestsPerMinute - (int)currentCount)`).
   - `X-Client-Name`: nombre normalizado del cliente.
8. **Control de cuota (`429`) o pase al siguiente middleware:**
   - Si `currentCount > maxRequestsPerMinute`: calcula `secondsRemaining = Math.Max(1, 60 - nowUtc.Second)`, responde `429 Too Many Requests`, establece `Retry-After`, registra una advertencia en el logger y devuelve el cuerpo JSON con `retryAfterSeconds`.
   - Si está dentro del límite: guarda `context.Items["ClientName"] = clientName` y llama a `await _next(context)`.

---

## 📊 Políticas de Rate Limiting (Diseño objetivo)

| Plan | Límite | Respuesta al exceder | Cabecera de recuperación |
| :--- | :---: | :---: | :---: |
| **Free** | `20 req/min` | `429 Too Many Requests` | `Retry-After` |
| **Pro** | `100 req/min` | `429 Too Many Requests` | `Retry-After` |
| **Enterprise** | `500 req/min` | `429 Too Many Requests` | `Retry-After` |

---

## 📂 Estructura del proyecto

```text
SmartApiGateway/
├── src/
│   ├── Gateway/                  # API Gateway (YARP, RateLimitMiddleware, GatewayDbContext)
│   └── Services/
│       └── Products.Api/         # Microservicio de productos (puerto 5101)
├── SmartApiGateway.sln
├── .gitignore
└── README.md
```

---

## ⚡ Cómo ejecutarlo en local

### Prerrequisitos
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- **Redis** y **PostgreSQL** activos en local (o vía Docker)
- JetBrains Rider, Visual Studio o terminal con `dotnet CLI`

### 1. Clonar el repositorio
```bash
git clone https://github.com/TomyEsqper/SmartApiGateway.git
cd SmartApiGateway
```

### 2. Compilar la solución
```bash
dotnet build SmartApiGateway.sln
```

### 3. Levantar los servicios (en terminales independientes)

**Terminal 1 — Products.Api (`5101`):**
```bash
dotnet run --project src/Services/Products.Api --urls http://localhost:5101
```

**Terminal 2 — Smart API Gateway (`5100`):**
```bash
dotnet run --project src/Gateway/SmartApiGateway.csproj --urls http://localhost:5100
```

---

## 🧪 Probar el enrutamiento y el Rate Limiting

Puedes ejecutar las peticiones desde `src/Gateway/SmartApiGateway.http` (en Rider/VS Code) o con `curl` / PowerShell:

### 1. Petición directa al microservicio
```http
GET http://localhost:5101/api/products
Accept: application/json
```

### 2. Petición a través del Gateway con `X-Api-Key`
YARP remueve `/products` y reenvía hacia `/api/products`:

```http
GET http://localhost:5100/products/api/products
X-Api-Key: free-key-123
Accept: application/json
```

**Respuesta esperada (`200 OK`):**
```json
[
  { "id": 1, "name": "Mechanical Keyboard", "price": 2500000 },
  { "id": 2, "name": "Gaming Mouse", "price": 150000 },
  { "id": 3, "name": "Monitor 27", "price": 950000 }
]
```

**Ejemplo de respuesta al exceder el límite (`429 Too Many Requests`):**
```json
{
  "error": "Rate limit exceeded",
  "client": "Unknown Client",
  "limitPerMinute": 20,
  "retryAfterSeconds": 42
}
```

---

## 🗺️ Roadmap de desarrollo

- [x] **Fase 1:** Solución base en .NET 10, `Products.Api` y enrutamiento funcional con YARP (`PathRemovePrefix`).
- [ ] **Fase 2:** Segundo microservicio (`Users.Api`), balanceo de carga (*Load Balancing*) y *Health Checks*.
- [x] **Fase 3:** Autenticación por **API Key**, validación de plan y gestión de clientes/planes con **PostgreSQL** (`EF Core`).
- [x] **Fase 4:** **Rate Limiting distribuido** con **Redis** (script Lua atómico, `429 Too Many Requests` + `Retry-After` y manejo de caída con `503`).
- [ ] **Fase 5:** Logging estructurado avanzado y observabilidad de peticiones.
- [ ] **Fase 6:** Contenedorización con **Docker Compose**, pruebas con **xUnit** y pipeline CI en **GitHub Actions**.

---

## 🛠️ Stack tecnológico

- **Runtime & Lenguaje:** .NET 10, C#
- **Reverse Proxy:** YARP (`Yarp.ReverseProxy`)
- **Almacenamiento & Caché:** Redis (`StackExchange.Redis` + Lua scripts), PostgreSQL (`Entity Framework Core`)
- **Infraestructura & Calidad (en progreso):** Docker Compose, xUnit, GitHub Actions
