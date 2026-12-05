# HRIS .NET

Project portofolio HRIS: ASP.NET Core MVC + microservices (.NET 10), SQL Server, Nginx, RabbitMQ, Docker.

## Status
Fase 1, langkah 1: struktur repo. Kode aplikasi belum ada.

## Struktur
- `src/`     : Web MVC dan service (Identity, Employee, Attendance, Payroll, Notification)
- `tests/`   : unit dan integration test
- `gateway/` : konfigurasi Nginx
- `docs/`    : dokumentasi

## Langkah 1: Git dan GitLab
1. Buat project kosong `hris-net` di GitLab (tanpa README).
2. Di terminal VS Code, di folder ini (ganti USERNAME):

```
git init -b main
git add .
git commit -m "chore: inisialisasi struktur repo"
git remote add origin https://gitlab.com/USERNAME/hris-net.git
git push -u origin main
git switch -c develop
git push -u origin develop
git switch -c feature/docker-compose
```

Aturan branch: lihat `docs/branching.md`.
