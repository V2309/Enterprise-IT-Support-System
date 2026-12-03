# DeskPilot — Enterprise IT Support System

<p align="center">
  <strong>Real-time enterprise workstation monitoring, remote diagnostics, IT asset &amp; borrow management, and AI-assisted support.</strong>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10" />
  <img src="https://img.shields.io/badge/ASP.NET%20Core-SignalR-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt="ASP.NET Core & SignalR" />
  <img src="https://img.shields.io/badge/PostgreSQL-4169E1?style=for-the-badge&logo=postgresql&logoColor=white" alt="PostgreSQL" />
  <img src="https://img.shields.io/badge/Next.js-15-000000?style=for-the-badge&logo=nextdotjs&logoColor=white" alt="Next.js 15" />
  <img src="https://img.shields.io/badge/React-19-61DAFB?style=for-the-badge&logo=react&logoColor=black" alt="React 19" />
  <img src="https://img.shields.io/badge/TypeScript-5.7-3178C6?style=for-the-badge&logo=typescript&logoColor=white" alt="TypeScript" />
  <img src="https://img.shields.io/badge/Tailwind%20CSS-3.4-06B6D4?style=for-the-badge&logo=tailwindcss&logoColor=white" alt="Tailwind CSS" />
  <img src="https://img.shields.io/badge/Avalonia%20UI-12.1-8B44AC?style=for-the-badge&logo=avaloniaui&logoColor=white" alt="Avalonia UI" />
  <img src="https://img.shields.io/badge/Docker-2496ED?style=for-the-badge&logo=docker&logoColor=white" alt="Docker" />
  <img src="https://img.shields.io/badge/Google%20Gemini-AI-8E75B2?style=for-the-badge&logo=googlegemini&logoColor=white" alt="Google Gemini" />
</p>

---

## Overview

**DeskPilot** is an **Enterprise IT Support System** that enables IT teams to monitor, diagnose, and remotely manage workstations across an organization in **real time**. Built on a **Client – Server – Admin – Web** architecture, it combines **SignalR** (WebSockets) and **REST APIs** backed by **PostgreSQL** to streamline hardware telemetry, incident ticketing, remote remediation, IT asset/borrow management, and AI-assisted troubleshooting.

## Key Features

- **Real-Time Hardware Telemetry** — Continuously tracks CPU, RAM, and Disk health across all workstations via 3-second SignalR heartbeats and automatic offline detection.
- **1-Click Incident Reporting & Live Chat** — Employees can submit quick issue tickets or custom problem descriptions directly from the system tray agent and chat with IT support in real time.
- **Remote Remediation Commands** — IT Admins can dispatch remote commands (e.g., Restart Print Spooler, Flush DNS) to targeted machines and receive execution results immediately.
- **IT Asset, Tool & Maintenance Management** — Track devices, internal IT tools, scheduled maintenance, and a shared Knowledge Base.
- **Self-Service Device Borrow Portal** — Web portal (`DeskPilot.Web`) allowing employees to browse available hardware, submit borrow requests, and track active loans.
- **AI Support Agent** — Integrated with Google Gemini (`AiAgentController`) to assist with diagnostics and knowledge lookup.
- **Audit Logging** — Records administrative actions and remote interventions (`ActionLogsController`) for traceability and reporting.

---

## Tech Stack

### Backend & Infrastructure
| Technology | Role |
|---|---|
| ![.NET 10](https://img.shields.io/badge/.NET%2010-512BD4?style=flat-square&logo=dotnet&logoColor=white) | Core runtime (`net10.0`) across Server, Desktop Clients, Shared library, and Tests |
| ![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-512BD4?style=flat-square&logo=dotnet&logoColor=white) | RESTful Web APIs, OpenAPI specification, and background services |
| ![SignalR](https://img.shields.io/badge/SignalR-WebSockets-00897B?style=flat-square&logo=socketdotio&logoColor=white) | Bi-directional real-time communication between Workstation Agents, Server, and Admin apps |
| ![EF Core](https://img.shields.io/badge/Entity%20Framework%20Core-10-512BD4?style=flat-square&logo=dotnet&logoColor=white) | ORM with `EFCore.NamingConventions` and startup auto-migrations |
| ![PostgreSQL](https://img.shields.io/badge/PostgreSQL-4169E1?style=flat-square&logo=postgresql&logoColor=white) | Primary relational database via `Npgsql.EntityFrameworkCore.PostgreSQL` |
| ![Google Gemini](https://img.shields.io/badge/Google%20Gemini-AI-8E75B2?style=flat-square&logo=googlegemini&logoColor=white) | AI agent integration for intelligent IT support |
| ![ImageKit](https://img.shields.io/badge/ImageKit-Media%20Storage-0052CC?style=flat-square&logo=cloudinary&logoColor=white) | Cloud image/media upload and delivery |
| ![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?style=flat-square&logo=docker&logoColor=white) | Containerized server deployment (`Dockerfile` & `docker-compose.yml`) |

### Desktop Applications
| Technology | Role |
|---|---|
| ![WPF](https://img.shields.io/badge/WPF-Windows%2010%2F11-0078D4?style=flat-square&logo=windows&logoColor=white) | Windows desktop UI for `DeskPilot.Client` (tray agent) and `DeskPilot.Admin` |
| ![WPF-UI](https://img.shields.io/badge/WPF--UI-4.3.0-0078D4?style=flat-square&logo=windows&logoColor=white) | Fluent Design components for WPF applications |
| ![Avalonia UI](https://img.shields.io/badge/Avalonia%20UI-12.1-8B44AC?style=flat-square&logo=avaloniaui&logoColor=white) | Cross-platform Admin desktop client (`DeskPilot.Admin.Avalonia`) with `FluentAvaloniaUI` |

### Web Portal (`DeskPilot.Web`)
| Technology | Role |
|---|---|
| ![Next.js](https://img.shields.io/badge/Next.js-15-000000?style=flat-square&logo=nextdotjs&logoColor=white) | React full-stack framework for the Device Borrow Portal |
| ![React](https://img.shields.io/badge/React-19-61DAFB?style=flat-square&logo=react&logoColor=black) | Component-based UI architecture |
| ![TypeScript](https://img.shields.io/badge/TypeScript-5.7-3178C6?style=flat-square&logo=typescript&logoColor=white) | Static typing across components, hooks, and API services |
| ![Tailwind CSS](https://img.shields.io/badge/Tailwind%20CSS-3.4-06B6D4?style=flat-square&logo=tailwindcss&logoColor=white) | Utility-first styling |
| ![Axios](https://img.shields.io/badge/Axios-5A29E4?style=flat-square&logo=axios&logoColor=white) | HTTP client for REST API communication |
| ![Lucide](https://img.shields.io/badge/Lucide%20Icons-F56565?style=flat-square&logo=lucide&logoColor=white) | Crisp vector icons (`lucide-react`) |

### Testing
| Technology | Role |
|---|---|
| ![xUnit](https://img.shields.io/badge/xUnit-2.9-512BD4?style=flat-square&logo=dotnet&logoColor=white) | Automated unit and integration tests (`DeskPilot.Tests`) |

---

## Project Structure

| Project | Stack | Description |
|---|---|---|
| **DeskPilot.Server** | ASP.NET Core, SignalR, EF Core, PostgreSQL | Central backend: business logic, REST APIs, SignalR hub (`SupportHub`), in-memory cache, and DB persistence |
| **DeskPilot.Client** | WPF (.NET 10, Windows) | Workstation system-tray agent: collects hardware metrics, sends heartbeats, executes remote commands, and submits tickets |
| **DeskPilot.Admin** | WPF (.NET 10, Windows) | Windows IT Admin console: live dashboard, ticket management, remote commands, assets, tools, and maintenance |
| **DeskPilot.Admin.Avalonia** | Avalonia UI (.NET 10, Cross-Platform) | Cross-platform IT Admin desktop application built with `FluentAvaloniaUI` |
| **DeskPilot.Web** | Next.js 15, React 19, TypeScript, Tailwind CSS | Employee web portal for browsing and borrowing IT devices |
| **DeskPilot.Shared** | .NET 10 Class Library | Shared DTOs, `HubProtocol`, and remote command definitions |
| **DeskPilot.Tests** | xUnit (.NET 10) | Test suite covering server and shared logic |

---

## How It Works

```text
┌───────────────────┐       SignalR (WebSocket)        ┌──────────────────────┐
│  DeskPilot.Client │  ──── Heartbeat (every 3s) ─────▶│   DeskPilot.Server   │
│   (Workstation)   │  ──── Incident Tickets ─────────▶│   (ASP.NET Core)     │
│                   │  ◀─── Remote Commands ───────────│                      │
└───────────────────┘  ──── Execution Results ────────▶└──────────────────────┘
                                                          │  ▲            ▲
                                                  SignalR │  │ REST API   │ REST API
                                                          ▼  │            │
┌───────────────────┐                               ┌──────────────────────┐
│   DeskPilot.Web   │──────────────────────────────▶│   DeskPilot.Admin    │
│  (Borrow Portal)  │                               │   (IT Dashboard)     │
└───────────────────┘                               └──────────────────────┘
```

1. **Telemetry Collection**: `DeskPilot.Client` gathers CPU, RAM, and Disk metrics every **3 seconds** and streams heartbeats to `DeskPilot.Server` over SignalR.
2. **In-Memory Caching & Persistence**: The server caches live machine states in RAM (`MachineStateCache`), broadcasts updates to connected Admin consoles in real time, and flushes batch writes to PostgreSQL every **30 seconds**.
3. **Offline Detection**: A background service (`HeartbeatMonitorService`) scans every **5 seconds**; if a workstation misses heartbeats for **15 seconds**, it is marked **Offline** and Admins are notified.
4. **Remote Execution**: Admins issue remediation commands (e.g., `RestartSpooler`, `FlushDns`) -> the server routes the command to the target workstation -> the client executes it and streams the result back.

---

## Security

- **API Key Authentication**: Requests authenticate via the `X-Api-Key` header with two distinct roles: `Admin` and `Agent`.
- **Timing-Attack Resistance**: API keys are compared in constant time using `CryptographicOperations.FixedTimeEquals`.
- **Role-Based Access Control**: REST endpoints are restricted to the `Admin` role; workstation `Agent` clients are scoped to the SignalR Hub.
- **Early Rejection Middleware**: Unauthorized or invalid requests are blocked (`401`/`403`) before reaching controllers or hubs.

---

## Getting Started & Deployment

### 1. Environment Configuration
Copy `.env.example` to `.env` and fill in your secrets (never commit `.env`):

```env
ConnectionStrings__DefaultConnection=Host=<host>;Port=5432;Database=<db>;Username=<user>;Password=<password>;SSL Mode=Require
Auth__AdminApiKey=<random-admin-key>
Auth__AgentApiKey=<random-agent-key>
ImageKit__PublicKey=<imagekit-public-key>
ImageKit__PrivateKey=<imagekit-private-key>
ImageKit__UrlEndpoint=<imagekit-url-endpoint>
Gemini__ApiKey=<gemini-api-key>
Gemini__Model=gemini-3.8-flash
```

### 2. Run the Server with Docker
```bash
docker compose up -d --build
```
The server listens on port `5000` and supports automatic EF Core migrations on startup (`Database__MigrateOnStartup=true` by default).

### 3. Run the Web Portal (`DeskPilot.Web`)
```bash
cd DeskPilot.Web
npm install
npm run dev
```

### 4. Build Desktop Clients & Tests
```bash
dotnet test DeskPilot.Tests/DeskPilot.Tests.csproj
dotnet build DeskPilot.slnx
```
