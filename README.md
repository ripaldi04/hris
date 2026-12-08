# HRIS .NET Microservices

Human Resource Information System yang dibangun dengan **ASP.NET Core MVC** dan arsitektur **microservices** di **.NET 10**.
HR mengelola karyawan, absensi, cuti, dan penggajian dari satu aplikasi web, sementara setiap domain berjalan sebagai service terpisah dengan database sendiri.

![Dashboard HRIS](docs/images/dashboard.png)

## Sorotan

- **6 microservice + 1 Web MVC:** Identity, Employee, Attendance, Payroll, Notification, dan Audit, masing-masing dengan database SQL Server sendiri.
- **Komunikasi sinkron dan asinkron:** REST antar-service untuk data yang dibutuhkan saat itu juga, dan event RabbitMQ dengan **outbox pattern** untuk notifikasi dan audit log.
- **Keamanan:** JWT dengan refresh token rotation, role-based access control, dan **MFA TOTP** dengan kode cadangan.
- **API Gateway Nginx** sebagai satu pintu masuk untuk Web dan semua API.
- **Kualitas:** 126 unit dan integration test, dokumentasi **OpenAPI + Scalar**, dan pipeline **GitLab CI** (build, test, docker).
- **Siap dijalankan:** seluruh sistem berjalan dengan satu perintah `docker compose up`.

## Arsitektur

```mermaid
flowchart LR
    user([Browser])
    gw[Nginx Gateway<br/>:8080]
    web[Web MVC<br/>Razor + Bootstrap]

    subgraph services[Microservices]
        id[Identity]
        emp[Employee]
        att[Attendance]
        pay[Payroll]
        notif[Notification]
        audit[Audit]
    end

    mq[(RabbitMQ<br/>exchange hris.events)]
    db[(SQL Server<br/>1 database per service)]
    mail[SMTP / Mailpit]

    user --> gw
    gw -->|/| web
    gw -->|/api/*| services
    web -->|REST + JWT| id & emp & att & pay
    att -->|REST| emp
    pay -->|REST| emp & att
    att & pay & emp & id -.->|outbox event| mq
    mq -.-> notif & audit
    notif --> mail
    services --- db
```

- **Gateway** meneruskan `/` ke Web MVC dan `/api/<service>/` ke service yang sesuai, serta membuang header internal dari request luar.
- **Web MVC** tidak punya database. Semua data diambil dari API dengan access token milik user yang login.
- **Sinkron (REST):** Attendance mengambil data karyawan dari Employee; Payroll mengambil data karyawan dan rekap absensi dari Employee dan Attendance.
- **Asinkron (RabbitMQ):** event ditulis ke tabel outbox dalam transaksi yang sama dengan perubahan data, lalu dikirim ke exchange `hris.events`. Notification mengirim email dan Audit menyimpan log aktivitas.

## Tech stack

| Bagian | Teknologi |
|---|---|
| Backend | C#, ASP.NET Core Web API (.NET 10), Entity Framework Core |
| Frontend | ASP.NET Core MVC, Razor View, Bootstrap, jQuery |
| Database | SQL Server 2022 (database terpisah per service) |
| Messaging | RabbitMQ 4 (topic exchange, dead-letter queue) |
| Keamanan | JWT, refresh token rotation, RBAC, MFA TOTP (RFC 6238), ASP.NET Core Data Protection |
| Gateway | Nginx |
| Dokumentasi API | OpenAPI + Scalar |
| Test | xUnit, `WebApplicationFactory` untuk integration test |
| DevOps | Docker, Docker Compose, GitLab CI |

## Keputusan teknis

| Masalah | Keputusan |
|---|---|
| Event bisa hilang bila RabbitMQ mati di tengah request | **Outbox pattern:** event disimpan bersama perubahan data dalam satu `SaveChanges`, lalu dikirim background service dengan publisher confirm. |
| Email bisa terkirim dua kali saat pesan diulang | Consumer **idempotent:** setiap pesan punya MessageId, dan pesan yang sudah tercatat terkirim dilewati. Gagal 5 kali dipindah ke dead-letter queue. |
| Refresh token yang bocor bisa dipakai terus | **Refresh token rotation:** token disimpan sebagai hash dan diganti setiap dipakai. Token lama yang dipakai ulang mencabut semua sesi user. |
| Akun bisa diambil alih hanya dengan password | **MFA TOTP** dengan token MFA berumur 5 menit, kunci 5 menit setelah 5 kode salah, rahasia dienkripsi, dan 8 kode cadangan berbentuk hash. |
| Audit log bisa dimanipulasi | Log **append-only:** DbContext menolak update dan delete, API hanya untuk membaca, dan rahasia tidak pernah ikut dicatat. |
| Query rekap dan penggajian lambat saat data bertambah | Index per pola query dan proyeksi langsung ke DTO. Lihat [docs/optimasi-query.md](docs/optimasi-query.md). |
| Slip gaji berubah setelah data karyawan diubah | Angka slip **disalin saat dihitung**, dan periode yang sudah final dikunci. |

## Struktur proyek

```
HRIS.sln
├── src/
│   ├── BuildingBlocks/   # kode bersama: kontrak event, outbox, RabbitMQ, audit, OpenAPI
│   ├── Identity/         # login, JWT, refresh token, user dan role, MFA
│   ├── Employee/         # karyawan, departemen, jabatan
│   ├── Attendance/       # absensi masuk/pulang, cuti dan persetujuan
│   ├── Payroll/          # data gaji, penggajian bulanan, slip gaji
│   ├── Notification/     # consumer RabbitMQ, email HTML lewat SMTP
│   ├── Audit/            # consumer RabbitMQ, log aktivitas append-only
│   └── Web/              # ASP.NET Core MVC (Razor + Bootstrap)
├── tests/                # unit dan integration test per service
├── gateway/nginx.conf    # API gateway
├── docs/                 # aturan branching dan optimasi query
├── docker-compose.yml
└── .gitlab-ci.yml
```

Setiap service API memakai susunan yang sama:

```
HRIS.<Service>.Api/
├── Controllers/   # endpoint HTTP, validasi input, otorisasi role
├── Services/      # logika bisnis
├── Domain/        # entity dan aturan domain
├── Data/          # DbContext EF Core dan migration
└── Contracts/     # DTO request dan response
```

## Menjalankan

Kebutuhan: Docker dan Docker Compose. .NET 10 SDK hanya diperlukan untuk menjalankan test atau membuat migration.

```
git clone https://github.com/ripaldi04/hris.git
cd hris
cp .env.example .env      # lalu ganti password di dalamnya
docker compose up -d
docker compose ps
```

Tunggu sampai semua container berstatus `healthy` (SQL Server butuh sekitar 30 detik). Migration berjalan otomatis saat service start.

| Layanan      | Alamat                        | Login                                    |
|--------------|-------------------------------|------------------------------------------|
| SQL Server   | `localhost,1433`              | `sa` / `MSSQL_SA_PASSWORD`               |
| RabbitMQ     | `localhost:5672`              | `RABBITMQ_USER` / `RABBITMQ_PASSWORD`    |
| RabbitMQ UI  | http://localhost:15672        | sama dengan RabbitMQ                     |
| **Aplikasi web** | **http://localhost:8080** | `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` |
| Gateway      | http://localhost:8080/health  | -                                        |
| Identity API | http://localhost:8080/api/identity/ | `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD` |
| Employee API | http://localhost:8080/api/employee/ | token JWT dari Identity API |
| Attendance API | http://localhost:8080/api/attendance/ | token JWT dari Identity API |
| Payroll API  | http://localhost:8080/api/payroll/ | token JWT dari Identity API |
| Notification API | http://localhost:8080/api/notification/ | token JWT Admin/HR |
| Audit API    | http://localhost:8080/api/audit/ | token JWT Admin (semua log) / HR (per karyawan) |
| Mailpit (email masuk) | http://localhost:8025 | - |

> Di Windows dengan Docker di WSL, jalankan perintah docker lewat `wsl docker ...` dan biarkan satu terminal WSL tetap terbuka, karena container ikut mati saat WSL berhenti.

Mematikan container:

```
docker compose down      # data tetap tersimpan di volume
docker compose down -v   # hapus data juga
```

Setelah mengubah kode service, build ulang image-nya: `docker compose up -d --build`.
Setelah mengubah `gateway/nginx.conf`, muat ulang Nginx: `docker compose restart gateway`.
Bila WSL hang saat build (memori VM kecil, misalnya 4 GB), build satu per satu: `docker compose build payroll-api`, lalu service berikutnya.

## Referensi per service

Detail endpoint, aturan bisnis, dan catatan desain setiap bagian.

### Identity service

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
| POST   | `/auth/mfa/verify`       | publik       | langkah kedua login: token MFA + kode        |
| GET    | `/auth/mfa`              | login        | status MFA dan sisa kode cadangan            |
| POST   | `/auth/mfa/setup`        | login        | rahasia baru dan alamat `otpauth://` untuk QR |
| POST   | `/auth/mfa/enable`       | login        | konfirmasi kode pertama, dapat 8 kode cadangan |
| POST   | `/auth/mfa/recovery-codes` | login      | buat ulang kode cadangan                     |
| POST   | `/auth/mfa/disable`      | login        | nonaktifkan MFA (butuh password + kode)      |
| POST   | `/users/{id}/mfa/reset`  | Admin        | reset MFA user (HP hilang), sesi user dicabut |

Catatan desain:
- Tidak ada pendaftaran mandiri. Akun Admin pertama dibuat otomatis dari `SEED_ADMIN_EMAIL` dan `SEED_ADMIN_PASSWORD` saat database masih kosong. User lain dibuat oleh Admin atau HR.
- Role: `Admin`, `HR`, `Employee`. Role ada di claim `role` pada JWT.
- Access token berlaku 15 menit, refresh token 7 hari. Refresh token disimpan sebagai hash dan diganti setiap kali dipakai. Bila token lama dipakai ulang, semua sesi user itu dicabut.
- Migration dijalankan otomatis saat service start.

Verifikasi dua langkah (MFA):
- TOTP standar RFC 6238 (6 angka, 30 detik), cocok dengan Google Authenticator, Microsoft Authenticator, Authy, dan sejenisnya.
- Bila MFA aktif, `POST /auth/login` membalas **202** berisi `mfaToken` (berlaku 5 menit, audience khusus sehingga tidak bisa dipakai memanggil API). Token akses baru didapat dari `POST /auth/mfa/verify`.
- Setiap kode hanya bisa dipakai sekali. Setelah 5 kode salah, verifikasi dikunci 5 menit (429).
- Rahasia TOTP disimpan terenkripsi (ASP.NET Core Data Protection). Kuncinya ada di volume `identity-keys`, jadi jangan hapus volume itu selama ada user yang memakai MFA.
- 8 kode cadangan (format `XXXXX-XXXXX`) disimpan sebagai hash, masing-masing sekali pakai.

### Employee service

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

### Attendance service

Web API berbasis controller di `src/Attendance/HRIS.Attendance.Api`, database `HRIS_Attendance`. Lewat gateway, semua endpoint diawali `/api/attendance`.
Data karyawan (nomor, nama, departemen) diambil dari `GET /employees/me` di Employee API dengan token user yang sama, lalu disimpan sebagai salinan di setiap catatan.

| Method | Endpoint                    | Akses        | Keterangan                                        |
|--------|-----------------------------|--------------|---------------------------------------------------|
| GET    | `/attendance/today`         | login        | status absensi hari ini                           |
| POST   | `/attendance/check-in`      | login        | absen masuk, terlambat dihitung otomatis          |
| POST   | `/attendance/check-out`     | login        | absen pulang                                      |
| GET    | `/attendance/me`            | login        | riwayat sebulan (`?year=&month=`)                 |
| GET    | `/attendance`               | Admin, HR    | rekap harian (`?date=&departmentId=&page=`)       |
| POST   | `/leaves`                   | login        | ajukan cuti: `Annual`, `Sick`, `Unpaid`           |
| GET    | `/leaves/me`                | login        | riwayat pengajuan sendiri                         |
| GET    | `/leaves/balance`           | login        | saldo cuti tahunan (`?year=`)                     |
| POST   | `/leaves/{id}/cancel`       | login        | batalkan pengajuan sendiri yang masih menunggu    |
| GET    | `/leaves`                   | Admin, HR    | semua pengajuan (`?status=&page=`)                |
| POST   | `/leaves/{id}/approve`, `/reject` | Admin, HR | body `{ "note": "..." }`                     |

Catatan desain:
- Zona waktu `Asia/Jakarta` (WIB), hari kerja Senin–Jumat, jam kerja 08:00–17:00. Terlambat bila masuk lewat 08:15; menit terlambat dihitung dari 08:00. Semua bisa diubah di bagian `Attendance` pada `appsettings.json`.
- Absen hanya bisa bila akun sudah dihubungkan ke data karyawan yang aktif, sekali sehari, di hari kerja, dan bukan di hari cuti yang disetujui.
- Cuti tahunan 12 hari per tahun. Yang dihitung hanya hari kerja; satu pengajuan paling banyak 30 hari kerja dan tidak boleh melewati pergantian tahun.
- Pengajuan yang bertumpuk dengan pengajuan lain (menunggu atau disetujui) ditolak. Saldo dicek ulang saat disetujui.
- Peninjau tidak boleh menyetujui pengajuannya sendiri.
- Penolakan karena aturan bisnis dikembalikan sebagai 400 atau 409, bukan 403. 403 hanya untuk role yang tidak cukup.
- Saat cuti disetujui atau ditolak, event `attendance.leave.reviewed` dikirim lewat outbox (lihat bagian RabbitMQ).

### Payroll service

Web API berbasis controller di `src/Payroll/HRIS.Payroll.Api`, database `HRIS_Payroll`. Lewat gateway, semua endpoint diawali `/api/payroll`.
Data karyawan diambil dari Employee API dan rekap absensi dari Attendance API, memakai token Admin/HR yang sedang login.

| Method | Endpoint                    | Akses        | Keterangan                                        |
|--------|-----------------------------|--------------|---------------------------------------------------|
| GET    | `/salaries`                 | Admin, HR    | semua data gaji                                   |
| GET/PUT | `/salaries/{employeeId}`   | Admin, HR    | gaji pokok, tunjangan tetap, uang makan per hari  |
| GET    | `/runs`                     | Admin, HR    | daftar penggajian per periode                     |
| POST   | `/runs`                     | Admin, HR    | `{ "year": 2026, "month": 12 }` hitung draf, atau hitung ulang draf yang ada |
| GET    | `/runs/{id}`                | Admin, HR    | penggajian beserta semua slip                     |
| POST   | `/runs/{id}/finalize`       | Admin, HR    | kunci periode, slip terlihat karyawan, email dikirim |
| GET    | `/payslips/me`              | login        | slip gaji final milik sendiri                     |
| GET    | `/payslips/{id}`            | login        | karyawan: hanya slip final miliknya; Admin/HR: semua |

Cara hitung (disederhanakan untuk portofolio, tarif ada di bagian `Payroll` pada `appsettings.json`):
- Pendapatan = gaji pokok + tunjangan tetap + uang makan x hari hadir.
- Potongan cuti di luar tanggungan = (gaji pokok + tunjangan tetap) / hari kerja x hari cuti. Hari kerja = Senin–Jumat dalam bulan itu.
- Potongan terlambat = menit terlambat x Rp1.000.
- BPJS bagian karyawan dari gaji pokok + tunjangan tetap: Kesehatan 1% (batas upah Rp12 juta), JHT 2%, JP 1% (batas upah Rp10.547.400).
- PPh 21 metode disetahunkan: (pendapatan - potongan absensi - biaya jabatan 5% maks. Rp500 ribu - JHT - JP) x 12 - PTKP TK/0 Rp54 juta, tarif progresif 5/15/25/30/35%, dibagi 12. Belum memakai tarif efektif (TER) dan status PTKP per karyawan.
- Karyawan berstatus Aktif atau Cuti panjang yang belum punya data gaji dilewati dan dilaporkan saat menghitung.
- Angka slip disalin saat dihitung. Periode yang sudah final tidak bisa dihitung ulang.

### RabbitMQ dan Notification service

Event dikirim ke exchange topic `hris.events`. Kontraknya di `src/BuildingBlocks/HRIS.BuildingBlocks/Messaging/IntegrationEvents.cs`.

| Event (routing key)          | Dikirim oleh | Kapan                         | Email ke karyawan          |
|------------------------------|--------------|-------------------------------|----------------------------|
| `payroll.payslip.issued`     | Payroll      | penggajian difinalkan         | "Slip gaji Desember 2026"  |
| `attendance.leave.reviewed`  | Attendance   | cuti disetujui atau ditolak   | "Pengajuan cuti disetujui/ditolak" |

Alur dan jaminannya:
- **Outbox.** Service tidak mengirim ke RabbitMQ di tengah request. Event ditulis ke tabel `OutboxMessages` dalam `SaveChanges` yang sama dengan perubahan datanya, lalu dikirim oleh background service setiap 5 detik dengan publisher confirm. Jadi kalau RabbitMQ mati, event tidak hilang; terkirim setelah RabbitMQ hidup lagi.
- **Consumer.** Notification service (`src/Notification/HRIS.Notification.Api`) membaca antrean `notification.email`, membuat email HTML, dan mengirim lewat SMTP. Saat development SMTP-nya Mailpit; buka http://localhost:8025 untuk melihat email.
- **Tidak dobel.** Setiap pesan punya MessageId (= id outbox). Pesan yang sudah tercatat terkirim di tabel `NotificationLogs` tidak dikirim lagi.
- **Gagal kirim.** Pesan dikembalikan ke antrean dan dicoba lagi, maksimal 5 kali, lalu dipindah ke antrean `notification.email.dead`.
- `GET /api/notification/notifications` (Admin/HR) menampilkan riwayat email.

### Log aktivitas dan riwayat login

**Log aktivitas (audit trail).** Aksi penting dicatat sebagai event `audit.recorded` lewat outbox yang sama, jadi catatan ikut tersimpan (atau ikut batal) bersama perubahan datanya. Audit service (`src/Audit/HRIS.Audit.Api`) membaca antrean `audit.log` dan menyimpannya di tabel `AuditLogs` (database `HRIS_Audit`).

- Yang dicatat: data dan status karyawan, departemen dan jabatan, gaji, hitung dan finalisasi penggajian, persetujuan cuti, serta akun (undangan, aktivasi, peran, aktif/nonaktif, reset dan aktif/nonaktif MFA).
- Setiap catatan berisi pelaku, waktu, ringkasan, dan daftar field yang berubah beserta nilai sebelum dan sesudahnya. Rahasia (password, token) tidak pernah ikut dicatat.
- Catatan hanya bisa ditambah. DbContext menolak perubahan dan penghapusan, dan API-nya hanya untuk membaca.
- `GET /api/audit/audit` (Admin) dengan filter `search`, `action` (atau awalan seperti `user.`), `service`, `actorId`, `from`, `to`. `GET /api/audit/audit/employee/{id}` (Admin/HR) untuk riwayat satu karyawan.

**Riwayat login.** Identity mencatat setiap login berhasil dan gagal di tabel `LoginAttempts`, berisi email, alasan gagal (password salah, akun nonaktif, kode MFA salah, dan seterusnya), alamat IP, dan browser. Web meneruskan IP dan browser pengguna lewat header `X-Client-IP`/`X-Client-User-Agent`; gateway membuang header itu dari request luar supaya tidak bisa dipalsukan.
- `GET /api/identity/auth/logins`: riwayat login akun sendiri.
- `GET /api/identity/users/logins` (Admin): semua akun, termasuk percobaan dengan email yang tidak terdaftar.

### Web MVC

Aplikasi ASP.NET Core MVC (Razor View + Bootstrap) di `src/Web/HRIS.Web`, dibuka lewat http://localhost:8080.
Aplikasi ini tidak punya database sendiri; semua data diambil dari Identity API, Employee API, Attendance API, dan Payroll API.

| Halaman              | Akses       | Isi                                                     |
|----------------------|-------------|---------------------------------------------------------|
| Masuk / Keluar       | publik      | login dengan akun Identity                              |
| Beranda              | login       | Admin/HR: ringkasan jumlah karyawan; Employee: kartu jabatan |
| Profil saya          | login       | data karyawan milik akun yang login                     |
| Karyawan             | Admin, HR   | cari, filter, tambah, ubah, ubah status, hubungkan ke akun login |
| Departemen, Jabatan  | login       | Admin/HR menambah dan mengubah; hanya Admin yang menghapus |
| Absensi              | login       | absen masuk/pulang dan riwayat per bulan                |
| Cuti                 | login       | saldo cuti, form pengajuan, riwayat, batalkan pengajuan |
| Rekap absensi        | Admin, HR   | absensi semua karyawan per tanggal dan departemen       |
| Persetujuan cuti     | Admin, HR   | setujui atau tolak pengajuan dengan catatan             |
| Slip gaji            | login       | daftar slip gaji final milik sendiri, cetak atau simpan PDF |
| Penggajian           | Admin, HR   | hitung gaji per bulan, hitung ulang draf, finalkan      |
| Data gaji            | Admin, HR   | di halaman detail karyawan: gaji pokok, tunjangan, uang makan |
| Keamanan             | login       | aktifkan MFA lewat QR code, kode cadangan, nonaktifkan MFA |

Cara kerja login:
- Web memanggil `POST /auth/login` di Identity API, lalu menyimpan access token dan refresh token di cookie login yang terenkripsi (HttpOnly).
- Bila MFA aktif, Web menampilkan halaman "Verifikasi dua langkah" lalu menukar kode di `POST /auth/mfa/verify`.
- Setiap panggilan API membawa access token. Kalau tersisa kurang dari 60 detik, token diperbarui dulu lewat refresh token.
- Satu refresh token hanya ditukar sekali walaupun dua tab meminta bersamaan, supaya tidak memicu pencabutan semua sesi di Identity API.
- Kalau refresh ditolak (misalnya user dinonaktifkan), user otomatis logout dan diarahkan ke halaman login.
- Kunci enkripsi cookie disimpan di volume `web-keys`, jadi login tetap berlaku setelah container dibuat ulang.

### Dokumentasi API (OpenAPI + Scalar)

Saat `ASPNETCORE_ENVIRONMENT=Development` (bawaan docker compose), setiap service punya:
- dokumen OpenAPI di `/openapi/v1.json`
- halaman Scalar di `/scalar` untuk membaca dan mencoba endpoint

Buka langsung lewat port service, misalnya http://localhost:5101/scalar (Identity), :5103 (Employee), :5105 (Attendance), :5107 (Payroll), :5109 (Notification), :5111 (Audit).
Untuk endpoint yang butuh login: ambil `accessToken` dari `POST /auth/login` di Identity, lalu isi di bagian Authentication (Bearer).
Deskripsi endpoint diambil dari komentar XML di controller.

### Test

- Unit test per service (logika bisnis, perhitungan gaji, TOTP, dan lain-lain).
- Integration test Identity (`tests/HRIS.Identity.Tests/Integration`): API dijalankan utuh di memori dengan `WebApplicationFactory`
  (routing, validasi, JWT, role, MFA, dokumen OpenAPI), hanya SQL Server yang diganti database InMemory.

### GitLab CI

`.gitlab-ci.yml` berjalan untuk Merge Request, branch `main`/`develop`, dan tag:
1. **build**: `dotnet build` Release, warning dianggap error.
2. **test**: semua test, hasilnya tampil di tab Tests pada Merge Request (JUnit) beserta cakupan kode (Cobertura).
3. **docker**: build image setiap service. Di `main`/`develop`/tag, image di-push ke GitLab Container Registry (`$CI_REGISTRY_IMAGE/<service>`).

Runner butuh executor Docker dengan mode privileged untuk job docker (docker-in-docker). Shared runner gitlab.com sudah memenuhi.

### Optimasi query

Lihat `docs/optimasi-query.md`: pola query yang dipakai, daftar index per service, dan perubahan di Fase 5.

### Perintah pengembangan

```
dotnet test                                    # unit dan integration test
dotnet tool restore                            # pasang dotnet-ef lokal
dotnet ef migrations add NamaMigration --project src/<Service>/HRIS.<Service>.Api --output-dir Data/Migrations
```

## Alur kerja Git

Pengembangan memakai branch `feature/*` yang digabung lewat Merge Request ke `develop`, lalu ke `main`. Aturannya ada di [docs/branching.md](docs/branching.md).
