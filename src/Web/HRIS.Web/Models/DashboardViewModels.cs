using HRIS.Web.Infrastructure;

namespace HRIS.Web.Models;

public class DashboardViewModel
{
    /// <summary>Dashboard Admin/HR (ringkasan seluruh perusahaan).</summary>
    public ManagerDashboard? Manager { get; set; }

    /// <summary>Dashboard karyawan (data milik sendiri).</summary>
    public EmployeeDashboard? Employee { get; set; }
}

public class ManagerDashboard
{
    public DateOnly Today { get; set; }
    public int? TotalEmployees { get; set; }
    public int? ActiveEmployees { get; set; }
    public int? PresentToday { get; set; }
    public int? LateToday { get; set; }
    public int? PendingLeaves { get; set; }

    public ColumnChartModel? AttendanceTrend { get; set; }
    public DonutModel? EmployeeStatus { get; set; }
    public BarListModel? Departments { get; set; }
    public ColumnChartModel? PayrollTrend { get; set; }
    public DonutModel? LeaveStatus { get; set; }
    public List<LeaveDto>? PendingList { get; set; }
}

public class EmployeeDashboard
{
    public EmployeeDto Me { get; set; } = null!;
    public TodayDto? Today { get; set; }
    public LeaveBalanceDto? Balance { get; set; }
    public int? PresentThisMonth { get; set; }
    public int? LateMinutesThisMonth { get; set; }
    public string MonthLabel { get; set; } = "";

    public ColumnChartModel? WorkHours { get; set; }
    public DonutModel? Leave { get; set; }
    public ColumnChartModel? NetPay { get; set; }
}
