# HRIS .NET

Project portofolio HRIS: ASP.NET Core MVC + microservices (.NET 10), SQL Server, Nginx, RabbitMQ, Docker.

Repo: https://gitlab.com/ceritech-group/hris

## Status
Fase 1: infrastruktur Docker dan Identity service (login JWT, refresh token, user dan role) sudah jalan.
Berikutnya: Fase 2, Employee service dan halaman Web MVC.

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

> WSL mati sendiri beberapa detik setelah tidak ada terminal WSL yang terbuka, dan semua container ikut mati.
> Selama development, biarkan satu terminal Ubuntu (WSL) tetap terbuka.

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
| Identity API | http://localhost:8080/api/identity/ | `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` |

3. Mematikan container:

   ```
   wsl docker compose down      # data tetap tersimpan di volume
   wsl docker compose down -v   # hapus data juga
   ```

   Setelah mengubah kode service, build ulang image-nya: `wsl docker compose up -d --build`.

## Identity service

Web API berbasis controller di `src/Identity/HRIS.Identity.Api`. Lewat gateway, semua endpoint diawali `/api/identity`.

| Method | Endpoint                 | Akses        | Keterangan                                   |
|--------|--------------------------|--------------|----------------------------------------------|
| POST   | `/auth/login`            | publik       | email + password -> access token dan refresh token |
| POST   | `/auth/refresh`          | publik       | tukar refresh token dengan pasangan token baru |
| POST   | `/auth/logout`           | publik       | cabut refresh token                          |
| GET    | `/auth/me`               | login        | data user yang sedang login                  |
| GET    | `/users`                 | Admin, HR    | daftar user                                  |
| POST   | `/users`                 | Admin, HR    | buat user (HR hanya boleh role Employee)     |
| PUT    | `/users/{id}/roles`      | Admin        | ganti role, sesi user dicabut                |
| PUT    | `/users/{id}/active`     | Admin        | aktif/nonaktifkan user, sesi user dicabut    |

Catatan desain:
- Tidak ada pendaftaran mandiri. Akun Admin pertama dibuat otomatis dari `SEED_ADMIN_EMAIL` dan `SEED_ADMIN_PASSWORD` saat database masih kosong. User lain dibuat oleh Admin atau HR.
- Role: `Admin`, `HR`, `Employee`. Role ada di claim `role` pada JWT.
- Access token berlaku 15 menit, refresh token 7 hari. Refresh token disimpan sebagai hash dan diganti setiap kali dipakai. Bila token lama dipakai ulang, semua sesi user itu dicabut.
- Migration dijalankan otomatis saat service start.

Perintah pengembangan:

```
dotnet test                                    # unit test
dotnet tool restore                            # pasang dotnet-ef lokal
dotnet ef migrations add NamaMigration --project src/Identity/HRIS.Identity.Api --output-dir Data/Migrations
```
