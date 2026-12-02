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
- **Validar y normalizar credenciales** mediante autenticación por cabecera `X-Api-Key` (formato, existencia, estado activo y plan asignado en **PostgreSQL**).
- **Proteger los servicios** aplicando límites dinámicos por plan (*Free*, *Pro*, *Enterprise*) con ventanas de tiempo por minuto en UTC.
- **Garantizar atomicidad y resiliencia** ejecutando `INCR` + `EXPIRE` en un solo script Lua en **Redis**, devolviendo `429 Too Many Requests` (`Retry-After`) al superar el límite y `503 Service Unavailable` si Redis no está disponible.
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
