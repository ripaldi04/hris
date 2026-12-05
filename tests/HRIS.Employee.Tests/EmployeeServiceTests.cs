using HRIS.Employee.Api.Contracts;
using HRIS.Employee.Api.Domain;
using HRIS.Employee.Api.Services;

namespace HRIS.Employee.Tests;

public class EmployeeServiceTests
{
    [Fact]
    public async Task Create_membuat_nomor_karyawan_berurutan()
    {
        using var ctx = new TestContext();

        var a = await ctx.Employees.CreateAsync(ctx.NewEmployee("a@hris.test"));
        var b = await ctx.Employees.CreateAsync(ctx.NewEmployee("b@hris.test"));

        Assert.Equal("EMP-00001", a.Value!.EmployeeNumber);
        Assert.Equal("EMP-00002", b.Value!.EmployeeNumber);
        Assert.Equal("Developer", a.Value.PositionName);
        Assert.Equal("Active", a.Value.Status);
    }

    [Fact]
    public async Task Create_menyimpan_email_huruf_kecil_dan_menolak_email_ganda()
    {
        using var ctx = new TestContext();
        var first = await ctx.Employees.CreateAsync(ctx.NewEmployee("Budi@HRIS.test"));

        var dup = await ctx.Employees.CreateAsync(ctx.NewEmployee("budi@hris.test"));

        Assert.Equal("budi@hris.test", first.Value!.Email);
        Assert.Equal(ResultKind.Conflict, dup.Kind);
    }

    [Fact]
    public async Task Create_menolak_jabatan_dari_departemen_lain()
    {
        using var ctx = new TestContext();
        var fin = new Department { Code = "FIN", Name = "Finance" };
        ctx.Db.Add(fin);
        await ctx.Db.SaveChangesAsync();

        var result = await ctx.Employees.CreateAsync(ctx.NewEmployee() with { DepartmentId = fin.Id });

        Assert.Equal(ResultKind.Invalid, result.Kind);
    }

    [Fact]
    public async Task Create_menolak_jabatan_nonaktif()
    {
        using var ctx = new TestContext();
        ctx.Developer.IsActive = false;
        await ctx.Db.SaveChangesAsync();

        var result = await ctx.Employees.CreateAsync(ctx.NewEmployee());

        Assert.Equal(ResultKind.Invalid, result.Kind);
    }

    [Fact]
    public async Task Satu_akun_login_hanya_untuk_satu_karyawan()
    {
        using var ctx = new TestContext();
        var userId = Guid.NewGuid();
        await ctx.Employees.CreateAsync(ctx.NewEmployee("a@hris.test", userId));

        var second = await ctx.Employees.CreateAsync(ctx.NewEmployee("b@hris.test", userId));

        Assert.Equal(ResultKind.Conflict, second.Kind);
        Assert.Equal("a@hris.test", (await ctx.Employees.GetByUserIdAsync(userId))!.Email);
    }

    [Fact]
    public async Task Update_mengganti_jabatan_dan_tetap_mengizinkan_email_sendiri()
    {
        using var ctx = new TestContext();
        var created = (await ctx.Employees.CreateAsync(ctx.NewEmployee())).Value!;

        var updated = await ctx.Employees.UpdateAsync(created.Id, ctx.NewEmployee() with { PositionId = ctx.Support.Id });

        Assert.Equal(ResultKind.Ok, updated.Kind);
        Assert.Equal("Support", updated.Value!.PositionName);
        Assert.Equal(created.EmployeeNumber, updated.Value.EmployeeNumber);
    }

    [Fact]
    public async Task SetStatus_mengubah_status_tanpa_menghapus()
    {
        using var ctx = new TestContext();
        var created = (await ctx.Employees.CreateAsync(ctx.NewEmployee())).Value!;

        var result = await ctx.Employees.SetStatusAsync(created.Id, EmploymentStatus.Resigned);

        Assert.Equal("Resigned", result.Value!.Status);
        Assert.NotNull(await ctx.Employees.GetAsync(created.Id));
    }

    [Fact]
    public async Task List_mendukung_pencarian_filter_dan_halaman()
    {
        using var ctx = new TestContext();
        for (var i = 1; i <= 5; i++)
            await ctx.Employees.CreateAsync(ctx.NewEmployee($"user{i}@hris.test") with { FullName = $"Karyawan {i}" });
        await ctx.Employees.CreateAsync(ctx.NewEmployee("sari@hris.test") with { FullName = "Sari Dewi" });

        var page2 = await ctx.Employees.ListAsync(new EmployeeQuery(null, null, null, Page: 2, PageSize: 4));
        var search = await ctx.Employees.ListAsync(new EmployeeQuery("Sari", null, null));
        var huge = await ctx.Employees.ListAsync(new EmployeeQuery(null, null, null, PageSize: 5000));

        Assert.Equal(6, page2.TotalCount);
        Assert.Equal(2, page2.Items.Count);
        Assert.Equal(2, page2.TotalPages);
        Assert.Single(search.Items);
        Assert.Equal(EmployeeService.MaxPageSize, huge.PageSize);
    }
}

public class OrganizationServiceTests
{
    [Fact]
    public async Task Kode_departemen_disimpan_huruf_besar_dan_harus_unik()
    {
        using var ctx = new TestContext();

        var created = await ctx.Org.SaveDepartmentAsync(null, new DepartmentRequest("fin", "Finance"));
        var dup = await ctx.Org.SaveDepartmentAsync(null, new DepartmentRequest("FIN", "Finance 2"));

        Assert.Equal("FIN", created.Value!.Code);
        Assert.Equal(ResultKind.Conflict, dup.Kind);
    }

    [Fact]
    public async Task Departemen_yang_masih_dipakai_tidak_bisa_dihapus()
    {
        using var ctx = new TestContext();

        var result = await ctx.Org.DeleteDepartmentAsync(ctx.It.Id);

        Assert.Equal(ResultKind.Conflict, result.Kind);
    }

    [Fact]
    public async Task Jabatan_yang_dipakai_karyawan_tidak_bisa_dihapus_atau_dipindah_departemen()
    {
        using var ctx = new TestContext();
        await ctx.Employees.CreateAsync(ctx.NewEmployee());
        var fin = (await ctx.Org.SaveDepartmentAsync(null, new DepartmentRequest("FIN", "Finance"))).Value!;

        var delete = await ctx.Org.DeletePositionAsync(ctx.Developer.Id);
        var move = await ctx.Org.SavePositionAsync(ctx.Developer.Id, new PositionRequest("IT-DEV", "Developer", fin.Id));

        Assert.Equal(ResultKind.Conflict, delete.Kind);
        Assert.Equal(ResultKind.Conflict, move.Kind);
    }

    [Fact]
    public async Task Jabatan_kosong_bisa_dihapus()
    {
        using var ctx = new TestContext();

        var result = await ctx.Org.DeletePositionAsync(ctx.Support.Id);

        Assert.Equal(ResultKind.Ok, result.Kind);
        Assert.Null(await ctx.Org.GetPositionAsync(ctx.Support.Id));
    }
}
