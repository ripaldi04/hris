# HRIS .NET

Project portofolio HRIS: ASP.NET Core MVC + microservices (.NET 10), SQL Server, Nginx, RabbitMQ, Docker.

Repo: https://gitlab.com/ceritech-group/hris

## Status
- Fase 1 selesai: infrastruktur Docker dan Identity service (login JWT, refresh token, user dan role).
- Fase 2 selesai: Employee service (karyawan, departemen, jabatan) dan halaman Web MVC.
- Berikutnya: Fase 3, Attendance service (absensi dan cuti).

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
| **Aplikasi web** | **http://localhost:8080** | `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` |
| Gateway      | http://localhost:8080/health  | -                                        |
| Identity API | http://localhost:8080/api/identity/ | `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` |
| Employee API | http://localhost:8080/api/employee/ | token JWT dari Identity API |

3. Mematikan container:

   ```
   wsl docker compose down      # data tetap tersimpan di volume
   wsl docker compose down -v   # hapus data juga
   ```

   Setelah mengubah kode service, build ulang image-nya: `wsl docker compose up -d --build`.
   Setelah mengubah `gateway/nginx.conf`, muat ulang Nginx: `wsl docker compose restart gateway`.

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

## Employee service

Web API berbasis controller di `src/Employee/HRIS.Employee.Api`, database `HRIS_Employee`. Lewat gateway, semua endpoint diawali `/api/employee`.
Service ini tidak membuat token; ia memvalidasi JWT dari Identity service dengan `JWT_KEY` yang sama.

| Method | Endpoint                    | Akses        | Keterangan                                        |
|--------|-----------------------------|--------------|---------------------------------------------------|
| GET    | `/departments`              | login        | daftar departemen (`?includeInactive=true`)       |
| POST/PUT | `/departments[/{id}]`     | Admin, HR    | buat/ubah departemen                              |
| DELETE | `/departments/{id}`         | Admin        | hanya bila tidak punya jabatan dan karyawan       |
| GET    | `/positions`                | login        | daftar jabatan (`?departmentId=`)                 |
| POST/PUT | `/positions[/{id}]`       | Admin, HR    | buat/ubah jabatan                                 |
| DELETE | `/positions/{id}`           | Admin        | hanya bila tidak dipakai karyawan                 |
| GET    | `/employees`                | Admin, HR    | `?search=&departmentId=&status=&page=&pageSize=`  |
| GET    | `/employees/{id}`           | Admin, HR    | detail karyawan                                   |
| GET    | `/employees/me`             | login        | data karyawan milik akun yang login               |
| POST/PUT | `/employees[/{id}]`       | Admin, HR    | tambah/ubah karyawan                              |
| PUT    | `/employees/{id}/status`    | Admin, HR    | `Active`, `OnLeave`, `Resigned`, `Terminated`     |

Catatan desain:
- Nomor karyawan dibuat otomatis: `EMP-00001`, `EMP-00002`, ...
- Data karyawan tidak dihapus; yang diubah statusnya.
- Karyawan dihubungkan ke akun login lewat `userId` (id user di Identity service). Satu akun untuk satu karyawan.
- Jabatan milik satu departemen; karyawan harus memakai jabatan dari departemennya sendiri.
- Saat database masih kosong, contoh departemen HR, IT, FIN beserta jabatannya dibuat otomatis.

## Web MVC

Aplikasi ASP.NET Core MVC (Razor View + Bootstrap) di `src/Web/HRIS.Web`, dibuka lewat http://localhost:8080.
Aplikasi ini tidak punya database sendiri; semua data diambil dari Identity API dan Employee API.

| Halaman              | Akses       | Isi                                                     |
|----------------------|-------------|---------------------------------------------------------|
| Masuk / Keluar       | publik      | login dengan akun Identity                              |
| Beranda              | login       | Admin/HR: ringkasan jumlah karyawan; Employee: kartu jabatan |
| Profil saya          | login       | data karyawan milik akun yang login                     |
| Karyawan             | Admin, HR   | cari, filter, tambah, ubah, ubah status, hubungkan ke akun login |
| Departemen, Jabatan  | login       | Admin/HR menambah dan mengubah; hanya Admin yang menghapus |

Cara kerja login:
- Web memanggil `POST /auth/login` di Identity API, lalu menyimpan access token dan refresh token di cookie login yang terenkripsi (HttpOnly).
- Setiap panggilan API membawa access token. Kalau tersisa kurang dari 60 detik, token diperbarui dulu lewat refresh token.
- Satu refresh token hanya ditukar sekali walaupun dua tab meminta bersamaan, supaya tidak memicu pencabutan semua sesi di Identity API.
- Kalau refresh ditolak (misalnya user dinonaktifkan), user otomatis logout dan diarahkan ke halaman login.
- Kunci enkripsi cookie disimpan di volume `web-keys`, jadi login tetap berlaku setelah container dibuat ulang.

## Perintah pengembangan

```
dotnet test                                    # unit test
dotnet tool restore                            # pasang dotnet-ef lokal
dotnet ef migrations add NamaMigration --project src/<Service>/HRIS.<Service>.Api --output-dir Data/Migrations
```
