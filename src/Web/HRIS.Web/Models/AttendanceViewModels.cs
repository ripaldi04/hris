using System.ComponentModel.DataAnnotations;
using HRIS.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace HRIS.Web.Models;

public class MyAttendanceViewModel
{
    public TodayDto Today { get; set; } = null!;
    public List<AttendanceDto> History { get; set; } = [];
    public int Year { get; set; }
    public int Month { get; set; }
    public string MonthLabel => new DateTime(Year, Month, 1).ToString("MMMM yyyy", new System.Globalization.CultureInfo("id-ID"));
}

public class DailyAttendanceViewModel
{
    public DateOnly Date { get; set; }
    public int? DepartmentId { get; set; }
    public PagedResult<AttendanceDto> Result { get; set; } = new([], 1, 50, 0, 0);
    public List<SelectListItem> Departments { get; set; } = [];
}

public class LeaveFormViewModel
{
    [Required(ErrorMessage = "Pilih jenis cuti.")]
    [Display(Name = "Jenis cuti")]
    public string Type { get; set; } = "Annual";

    [Required(ErrorMessage = "Tanggal mulai wajib diisi.")]
    [DataType(DataType.Date)]
    [Display(Name = "Mulai")]
    public DateOnly? StartDate { get; set; }

    [Required(ErrorMessage = "Tanggal selesai wajib diisi.")]
    [DataType(DataType.Date)]
    [Display(Name = "Selesai")]
    public DateOnly? EndDate { get; set; }

    [Required(ErrorMessage = "Alasan wajib diisi."), StringLength(500)]
    [Display(Name = "Alasan")]
    public string Reason { get; set; } = string.Empty;

    public object ToRequest() => new { Type, StartDate = StartDate!.Value, EndDate = EndDate!.Value, Reason };
}

public class MyLeavesViewModel
{
    public LeaveBalanceDto? Balance { get; set; }
    public List<LeaveDto> Leaves { get; set; } = [];
    public LeaveFormViewModel Form { get; set; } = new();
}

public class LeaveApprovalViewModel
{
    public string? Status { get; set; }
    public PagedResult<LeaveDto> Result { get; set; } = new([], 1, 20, 0, 0);
}
