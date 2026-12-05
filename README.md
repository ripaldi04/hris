# HRIS .NET

Project portofolio HRIS: ASP.NET Core MVC + microservices (.NET 10), SQL Server, Nginx, RabbitMQ, Docker.

Repo: https://gitlab.com/ceritech-group/hris

## Status
Fase 1, langkah 2: infrastruktur Docker (SQL Server, RabbitMQ, Nginx). Kode aplikasi belum ada.

## Struktur
- `src/`     : Web MVC dan service (Identity, Employee, Attendance, Payroll, Notification)
- `tests/`   : unit dan integration test
- `gateway/` : konfigurasi Nginx
- `docs/`    : dokumentasi

## Clone

```
git clone https://gitlab.com/ceritech-group/hris.git
cd hris
git switch develop
```

Aturan branch: lihat `docs/branching.md`.

## Menjalankan infrastruktur

Docker berjalan di WSL, jadi perintah docker dipanggil lewat `wsl`.

1. Salin `.env.example` menjadi `.env`, lalu ganti password-nya.

   ```
   copy .env.example .env
   ```

2. Jalankan container:

   ```
   wsl docker compose up -d
   wsl docker compose ps
   ```

   Tunggu sampai semua container berstatus `healthy` (SQL Server butuh sekitar 30 detik).

| Layanan      | Alamat                        | Login                                    |
|--------------|-------------------------------|------------------------------------------|
| SQL Server   | `localhost,1433`              | `sa` / `MSSQL_SA_PASSWORD`               |
| RabbitMQ     | `localhost:5672`              | `RABBITMQ_USER` / `RABBITMQ_PASSWORD`    |
| RabbitMQ UI  | http://localhost:15672        | sama dengan RabbitMQ                     |
| Gateway      | http://localhost:8080/health  | -                                        |

3. Mematikan container:

   ```
   wsl docker compose down      # data tetap tersimpan di volume
   wsl docker compose down -v   # hapus data juga
   ```
