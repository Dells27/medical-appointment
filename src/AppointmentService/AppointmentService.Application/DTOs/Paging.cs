namespace AppointmentService.Application.DTOs;

// One page of a list plus the total, so the UI can draw numbered pages
public class PagedResult<T>
{
    public List<T> items { get; set; } = new();
    public int total { get; set; }
    public int page { get; set; }
    public int pageSize { get; set; }

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) => new()
    {
        items = items.Select(map).ToList(),
        total = total,
        page = page,
        pageSize = pageSize
    };
}

// page/pageSize from the query string, clamped so nobody can ask for 10,000 rows
public readonly record struct PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public int Page { get; }
    public int PageSize { get; }
    public int Skip => (Page - 1) * PageSize;

    public PageRequest(int? page, int? pageSize)
    {
        Page = Math.Max(1, page ?? 1);
        PageSize = Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize);
    }
}

// Which appointments a list shows. "Today" is a calendar date sent by the browser.
//   Upcoming  active (Scheduled/Confirmed) from today on, soonest first
//   Pending   Scheduled (waiting for the doctor) from today on, soonest first
//   Past      Completed, NoShow, or active but the day already passed, newest first
//   Cancelled cancelled, newest first
//   History   everything that is not Upcoming (Past + Cancelled), newest first
public enum AppointmentListScope
{
    Upcoming,
    Pending,
    Past,
    Cancelled,
    History
}

public class AppointmentCountsResponse
{
    public int upcoming { get; set; }
    public int pending { get; set; }
    public int past { get; set; }
    public int cancelled { get; set; }
    public int history { get; set; }
}
