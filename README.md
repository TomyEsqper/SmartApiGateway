# 🚀 Smart API Gateway

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-13-239120?style=for-the-badge&logo=csharp&logoColor=white)
![YARP](https://img.shields.io/badge/Proxy-YARP-0078D4?style=for-the-badge&logo=microsoft&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-Distributed_Rate_Limiting-DC382D?style=for-the-badge&logo=redis&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?style=for-the-badge&logo=docker&logoColor=white)

Un **API Gateway inteligente** construido con **.NET 10** y **YARP (Yet Another Reverse Proxy)**, diseñado para actuar como punto de entrada único frente a múltiples microservicios backend, controlar picos de tráfico y proteger las APIs contra sobrecargas mediante políticas dinámicas de *rate limiting* distribuido.

---

## 🎯 El problema que resuelve

En arquitecturas distribuidas, exponer microservicios directamente al exterior complica la seguridad, el control de tráfico y la observabilidad. Un solo cliente puede enviar miles de solicitudes por minuto y degradar todo el sistema.

**Smart API Gateway** se ubica entre los clientes y los servicios internos para:
- **Centralizar el enrutamiento** con transformación de rutas basada en configuración.
- **Identificar clientes** mediante autenticación por **API Key**.
- **Proteger los servicios** aplicando límites dinámicos por plan (*Free*, *Pro*, *Enterprise*).
- **Escalar horizontalmente** compartiendo contadores de tráfico entre múltiples instancias del Gateway usando **Redis** (superando la limitación en memoria del *rate limiter* nativo de ASP.NET Core).

---

## 🏗️ Arquitectura

```mermaid
flowchart LR
    Client[Client Applications] -->|HTTP Requests| GW

    subgraph GW[Smart API Gateway - .NET 10 + YARP]
        Auth[API Key Auth] --> RL[Distributed Rate Limiting]
        RL --> Proxy[Reverse Proxy & Routing]
    end

    RL <--> Redis[(Redis<br/>Distributed Counters)]
    Auth -.-> PG[(PostgreSQL<br/>Clients & Policies)]

    Proxy -->|http://localhost:5101| Products[Products.Api]
    Proxy -->|Planned| Users[Users.Api]
```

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
│   ├── Gateway/                  # API Gateway (YARP, Middlewares, Auth, Rate Limiting)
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

### 3. Levantar los servicios (en dos terminales independientes)

**Terminal 1 — Products.Api (`5101`):**
```bash
dotnet run --project src/Services/Products.Api --urls http://localhost:5101
```

**Terminal 2 — Smart API Gateway (`5100`):**
```bash
dotnet run --project src/Gateway --urls http://localhost:5100
```

---

## 🧪 Probar el enrutamiento

Puedes ejecutar las peticiones desde `src/Gateway/SmartApiGateway.http` (en Rider/VS Code) o con `curl`:

**1. Petición directa al microservicio:**
```http
GET http://localhost:5101/api/products
Accept: application/json
```

**2. Petición a través del Gateway (YARP remueve `/products` y reenvía a `/api/products`):**
```http
GET http://localhost:5100/products/api/products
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

---

## 🗺️ Roadmap de desarrollo

- [x] **Fase 1:** Solución base en .NET 10, `Products.Api` y enrutamiento funcional con YARP (`PathRemovePrefix`).
- [ ] **Fase 2:** Segundo microservicio (`Users.Api`), balanceo de carga (*Load Balancing*) y *Health Checks*.
- [ ] **Fase 3:** Autenticación por **API Key** y gestión de clientes/planes con **PostgreSQL**.
- [ ] **Fase 4:** **Rate Limiting distribuido** con **Redis** (`429 Too Many Requests` + `Retry-After`).
- [ ] **Fase 5:** Logging estructurado y observabilidad de peticiones.
- [ ] **Fase 6:** Contenedorización con **Docker Compose**, pruebas con **xUnit** y pipeline CI en **GitHub Actions**.

---

## 🛠️ Stack tecnológico

- **Runtime & Lenguaje:** .NET 10, C#
- **Reverse Proxy:** YARP (`Yarp.ReverseProxy`)
- **Almacenamiento & Caché (en progreso):** Redis, PostgreSQL
- **Infraestructura & Calidad (en progreso):** Docker Compose, xUnit, GitHub Actions
