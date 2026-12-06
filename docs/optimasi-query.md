# Optimasi query dan index

Catatan pola query di semua service, beserta index yang mendukungnya.

## Pola yang dipakai di semua service

| Pola | Alasan |
| --- | --- |
| `AsNoTracking()` untuk semua query baca | EF tidak perlu menyimpan snapshot entity yang tidak akan diubah. |
| Proyeksi `Select(...)` langsung ke DTO | Hanya kolom yang dibutuhkan yang diambil dari database, tanpa `Include` berlebihan. |
| Paging `Skip/Take` dengan batas ukuran halaman (maks. 100) | Respons tidak pernah memuat seluruh tabel. |
| Filter berupa rentang tanggal (`>= awal && < akhir`) | Bisa memakai index. `Kolom.Year == tahun` membungkus kolom dengan fungsi sehingga index tidak terpakai (non-sargable). |
| Rekap dihitung di database (`GroupBy`, `Count`, `Sum`) | Data tidak ditarik baris demi baris ke aplikasi. |
| Data karyawan disalin (snapshot) ke Attendance dan Payroll | Tidak ada join lintas database atau panggilan API per baris (N+1). |

## Index per service

### Identity
| Tabel | Index | Dipakai oleh |
| --- | --- | --- |
| Users | `Email` (unik) | Login |
| RefreshTokens | `TokenHash` (unik), `UserId` (FK) | Refresh token, logout semua sesi |
| MfaRecoveryCodes | `(UserId, CodeHash)` (unik) | Verifikasi kode cadangan |

### Employee
| Tabel | Index | Dipakai oleh |
| --- | --- | --- |
| Employees | `EmployeeNumber` (unik) | Urutan daftar karyawan, nomor karyawan berikutnya |
| Employees | `Email` (unik), `UserId` (unik, filter `NOT NULL`) | Cek duplikat, profil "saya" |
| Employees | `DepartmentId` (FK), **`Status`** (baru) | Filter daftar karyawan |

Pencarian nama memakai `LIKE '%kata%'`, yang tidak bisa memakai index biasa. Untuk ratusan sampai beberapa ribu karyawan ini masih cepat. Bila data jauh lebih besar, pilihannya Full-Text Search SQL Server.

### Attendance
| Tabel | Index | Dipakai oleh |
| --- | --- | --- |
| AttendanceRecords | `(UserId, WorkDate)` (unik) | Absen hari ini, riwayat bulanan, cegah absen ganda |
| AttendanceRecords | `WorkDate` | Rekap harian dan rekap bulanan untuk penggajian |
| LeaveRequests | `(UserId, StartDate)` | Cuti saya, saldo cuti tahunan, cek bentrok tanggal |
| LeaveRequests | **`(Status, CreatedAt)`** (menggantikan `Status`) | Daftar persetujuan cuti: filter status lalu urut terbaru |
| OutboxMessages | `(PublishedAt, OccurredAt)` | Publisher outbox mengambil pesan yang belum terkirim |

### Payroll
| Tabel | Index | Dipakai oleh |
| --- | --- | --- |
| PayrollRuns | `(Year, Month)` (unik) | Satu proses gaji per bulan, urutan daftar |
| Payslips | `(RunId, EmployeeId)` (unik), `UserId` | Detail proses gaji, slip gaji saya |

### Notification
| Tabel | Index | Dipakai oleh |
| --- | --- | --- |
| NotificationLogs | `MessageId` (unik) | Idempoten: pesan yang sama tidak dikirim dua kali |
| NotificationLogs | `CreatedAt` | Daftar log terbaru |

## Perubahan di Fase 5

1. **Saldo cuti tahunan**: `StartDate.Year == year` diganti rentang `StartDate >= 1 Jan && < 1 Jan tahun berikutnya`, supaya index `(UserId, StartDate)` terpakai.
2. **Rekap bulanan untuk penggajian**: hasil `GroupBy` dimuat ke `Dictionary`. Sebelumnya `SingleOrDefault` di dalam loop, sehingga kompleksitasnya O(n²) terhadap jumlah karyawan.
3. **Index `LeaveRequests (Status, CreatedAt)`**: menggantikan index `Status` saja (migration `OptimizeLeaveIndexes`).
4. **Index `Employees.Status`** (migration `AddEmployeeStatusIndex`).

## Cara memeriksa rencana eksekusi

Di SQL Server (misalnya lewat Azure Data Studio atau `sqlcmd` di container `hris-sqlserver`):

```sql
SET STATISTICS IO ON;
-- jalankan query yang ingin diperiksa, lalu lihat "logical reads" dan Actual Execution Plan
```

Query SQL yang dibuat EF bisa dilihat dengan menaikkan log `Microsoft.EntityFrameworkCore.Database.Command` ke `Information` di `appsettings.Development.json`.
