namespace AccountSystem.Application.Common;

public class Page<T>
{
    public IReadOnlyList<T> Items { get; set; } = new List<T>();
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public long TotalCount { get; set; }
    public long TotalPages => PageSize > 0 ? (long)Math.Ceiling((decimal)TotalCount / PageSize) : 0;
}
