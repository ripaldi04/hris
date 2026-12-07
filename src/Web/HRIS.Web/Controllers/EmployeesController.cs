using HRIS.Web.Infrastructure;
using HRIS.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRIS.Web.Controllers;

[Authorize(Roles = AppRoles.AdminOrHR)]
public class EmployeesController(EmployeeApiClient api, UsersApiClient users, PayrollApiClient payroll, AuditApiClient audit) : Controller
{
    public async Task<IActionResult> Index(string? search, int? departmentId, string? status, int page = 1, CancellationToken ct = default)
    {
        var model = new EmployeeListViewModel
        {
            Search = search,
            DepartmentId = departmentId,
            Status = status,
            Result = await api.EmployeesAsync(search, departmentId, status, Math.Max(1, page), ct: ct),
            Departments = (await api.DepartmentsAsync(includeInactive: true, ct: ct))
                .Select(d => new SelectListItem(d.Name, d.Id.ToString(), d.Id == departmentId)).ToList(),
        };
        return View(model);
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken ct)
    {
        var r = await api.EmployeeAsync(id, ct);
        if (!r.Ok) return NotFound();
        var salary = (await payroll.SalaryAsync(id, ct)).Value;
        return View(new EmployeeDetailsViewModel
        {
            Employee = r.Value!,
            Salary = salary,
            SalaryForm = SalaryFormViewModel.From(salary),
            Account = await AccountOfAsync(r.Value!, ct),
            History = await HistoryAsync(id, ct),
        });
    }

    /// <summary>10 perubahan terakhir yang terkait karyawan ini. Null bila log aktivitas sedang tidak bisa dimuat.</summary>
    private async Task<List<AuditLogDto>?> HistoryAsync(Guid id, CancellationToken ct) =>
        await audit.EmployeeAsync(id, 10, ct) is { Ok: true, Value: { } page } ? page.Items : null;

    /// <summary>Simpan komponen gaji tetap karyawan (Payroll API).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Salary(Guid id, [Bind(Prefix = "SalaryForm")] SalaryFormViewModel form, CancellationToken ct)
    {
        if (ModelState.IsValid)
        {
            var saved = await payroll.SaveSalaryAsync(id, form.ToRequest(), ct);
            if (saved.Ok)
            {
                TempData["Success"] = "Data gaji disimpan.";
                return RedirectToAction(nameof(Details), new { id });
            }
            ModelState.AddModelError(string.Empty, saved.Error ?? "Gagal menyimpan data gaji.");
        }

        var r = await api.EmployeeAsync(id, ct);
        if (!r.Ok) return NotFound();
        return View(nameof(Details), new EmployeeDetailsViewModel
        {
            Employee = r.Value!,
            Salary = (await payroll.SalaryAsync(id, ct)).Value,
            SalaryForm = form,
            Account = await AccountOfAsync(r.Value!, ct),
            History = await HistoryAsync(id, ct),
        });
    }

    /// <summary>Kirim (atau kirim ulang) undangan akun ke email karyawan, lalu hubungkan akunnya ke data karyawan.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invite(Guid id, CancellationToken ct)
    {
        var r = await api.EmployeeAsync(id, ct);
        if (!r.Ok) return NotFound();

        var result = await InviteEmployeeAsync(r.Value!, await AccountOfAsync(r.Value!, ct), ct);
        TempData[result.Ok ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Undang semua karyawan aktif yang belum punya akun login.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InviteAll(CancellationToken ct)
    {
        var pending = new List<EmployeeDto>();
        for (var page = 1; ; page++)
        {
            var batch = await api.EmployeesAsync(null, null, null, page, EmployeeApiClient.MaxPageSize, ct);
            pending.AddRange(batch.Items.Where(e => e.UserId is null && EmploymentStatuses.IsWorking(e.Status)));
            if (page >= batch.TotalPages) break;
        }

        if (pending.Count == 0)
        {
            TempData["Success"] = "Semua karyawan aktif sudah punya akun login.";
            return RedirectToAction(nameof(Index));
        }

        int invited = 0, linked = 0;
        var failed = new List<string>();
        foreach (var e in pending)
        {
            var result = await InviteEmployeeAsync(e, null, ct);
            if (!result.Ok) failed.Add($"{e.FullName} ({result.Message})");
            else if (result.Outcome == "AlreadyActive") linked++;
            else invited++;
        }

        var summary = $"Undangan dikirim ke {invited} karyawan.";
        if (linked > 0) summary += $" {linked} karyawan ternyata sudah punya akun aktif dan langsung dihubungkan.";
        TempData["Success"] = summary;
        if (failed.Count > 0)
            TempData["Error"] = $"Gagal untuk {failed.Count} karyawan: {string.Join("; ", failed)}";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken ct) =>
        View("Form", await FillListsAsync(new EmployeeFormViewModel { HireDate = DateOnly.FromDateTime(DateTime.Today) }, ct));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Create(EmployeeFormViewModel model, CancellationToken ct) => SaveAsync(null, model, ct);

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var r = await api.EmployeeAsync(id, ct);
        return r.Ok ? View("Form", await FillListsAsync(EmployeeFormViewModel.From(r.Value!), ct)) : NotFound();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Edit(Guid id, EmployeeFormViewModel model, CancellationToken ct) => SaveAsync(id, model, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(Guid id, string status, CancellationToken ct)
    {
        var before = await api.EmployeeAsync(id, ct);
        if (!before.Ok) return NotFound();

        var r = await api.SetStatusAsync(id, status, ct);
        if (!r.Ok)
        {
            TempData["Error"] = r.Error;
            return RedirectToAction(nameof(Details), new { id });
        }

        var message = $"Status diubah menjadi {EmploymentStatuses.Label(status)}.";

        // Karyawan yang keluar tidak boleh login lagi; bila kembali bekerja, akunnya diaktifkan lagi.
        var wasWorking = EmploymentStatuses.IsWorking(before.Value!.Status);
        var isWorking = EmploymentStatuses.IsWorking(status);
        if (r.Value!.UserId is { } userId && wasWorking != isWorking)
        {
            var account = await users.SetActiveAsync(userId, isWorking, ct);
            if (account.Ok)
                message += isWorking ? " Akun loginnya diaktifkan kembali." : " Akun loginnya dinonaktifkan.";
            else
                TempData["Error"] = $"Status tersimpan, tapi akun login tidak bisa diubah otomatis: {account.Error ?? "akses ditolak"}. Minta Admin mengubahnya.";
        }

        TempData["Success"] = message;
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<IActionResult> SaveAsync(Guid? id, EmployeeFormViewModel model, CancellationToken ct)
    {
        model.Id = id;
        if (!ModelState.IsValid)
            return View("Form", await FillListsAsync(model, ct));

        var r = await api.SaveEmployeeAsync(id, model.ToRequest(), ct);
        if (!r.Ok)
        {
            if (r.NotFound) return NotFound();
            ModelState.AddModelError(string.Empty, r.Error ?? "Gagal menyimpan.");
            return View("Form", await FillListsAsync(model, ct));
        }

        TempData["Success"] = id is null
            ? $"Karyawan {r.Value!.FullName} ditambahkan dengan nomor {r.Value.EmployeeNumber}."
            : "Perubahan disimpan.";
        return RedirectToAction(nameof(Details), new { id = r.Value!.Id });
    }

    private async Task<UserDto?> AccountOfAsync(EmployeeDto e, CancellationToken ct) =>
        e.UserId is { } userId ? (await users.GetAsync(userId, ct)).Value : null;

    private record InviteOutcome(bool Ok, string Message, string? Outcome = null);

    private async Task<InviteOutcome> InviteEmployeeAsync(EmployeeDto e, UserDto? account, CancellationToken ct)
    {
        if (!EmploymentStatuses.IsWorking(e.Status))
            return new(false, $"{e.FullName} sudah tidak bekerja; undangan tidak dikirim.");
        if (account is { PendingActivation: false })
            return new(false, $"{e.FullName} sudah punya akun aktif ({account.Email}).");

        // Bila sudah terhubung ke akun yang belum aktif, kirim ulang ke email akun itu.
        var invite = await users.InviteAsync(account?.Email ?? e.Email, account?.FullName ?? e.FullName, ct);
        if (!invite.Ok)
            return new(false, invite.Error ?? "Undangan gagal dikirim.");

        var user = invite.Value!.User;
        if (e.UserId != user.Id)
        {
            var form = EmployeeFormViewModel.From(e);
            form.UserId = user.Id;
            var saved = await api.SaveEmployeeAsync(e.Id, form.ToRequest(), ct);
            if (!saved.Ok)
                return new(false, $"Akun dibuat, tapi gagal dihubungkan ke data karyawan: {saved.Error}");
        }

        return invite.Value.Outcome switch
        {
            "AlreadyActive" => new(true, $"{user.Email} sudah punya akun aktif, jadi tidak ada email yang dikirim. Akun itu sekarang terhubung ke {e.FullName}.", "AlreadyActive"),
            "Resent" => new(true, $"Undangan dikirim ulang ke {user.Email}. Tautan sebelumnya tidak berlaku lagi.", "Resent"),
            _ => new(true, $"Undangan dikirim ke {user.Email}. Tautan berlaku 3 hari.", "Invited"),
        };
    }

    private async Task<EmployeeFormViewModel> FillListsAsync(EmployeeFormViewModel model, CancellationToken ct)
    {
        var departments = await api.DepartmentsAsync(includeInactive: true, ct: ct);
        model.Departments = departments
            .Where(d => d.IsActive || d.Id == model.DepartmentId)
            .Select(d => new SelectListItem(d.Name, d.Id.ToString()))
            .ToList();

        model.Positions = (await api.PositionsAsync(includeInactive: true, ct: ct))
            .Where(p => p.IsActive || p.Id == model.PositionId)
            .ToList();

        model.Users = (await users.ListAsync(ct))
            .Where(u => u.IsActive || u.Id == model.UserId)
            .Select(u => new SelectListItem($"{u.Email} ({string.Join(", ", u.Roles)})", u.Id.ToString()))
            .ToList();

        return model;
    }
}
