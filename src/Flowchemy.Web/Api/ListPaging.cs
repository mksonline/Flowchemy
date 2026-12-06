using Microsoft.AspNetCore.Http.HttpResults;

namespace Flowchemy.Web.Api;

/// <summary>
/// The paging of the workspace lists (projects, variables, API keys): pages counted from 1, a page size up to
/// <see cref="MaxPageSize"/>, and the last page served when the one asked for is past the end (after a delete).
/// </summary>
internal static class ListPaging
{
    /// <summary>The page size when a list request names none.</summary>
    public const int DefaultPageSize = 12;

    /// <summary>The largest page size a list request may ask for.</summary>
    public const int MaxPageSize = 100;

    /// <summary>Checks a list request's page and page size.</summary>
    /// <param name="page">The page asked for, or <see langword="null"/> for the first.</param>
    /// <param name="pageSize">The page size asked for, or <see langword="null"/> for <see cref="DefaultPageSize"/>.</param>
    /// <param name="items">What the list holds, in words, such as "variables".</param>
    /// <returns>The problem to answer with, or <see langword="null"/> when the request is fine.</returns>
    public static ValidationProblem? Validate(int? page, int? pageSize, string items)
    {
        var errors = new Dictionary<string, string[]>();
        if (page < 1)
        {
            errors["page"] = ["Pages are counted from 1."];
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Ask for 1 to {MaxPageSize} {items} per page."];
        }

        return errors.Count == 0 ? null : TypedResults.ValidationProblem(errors, title: $"The {items[..^1]} list request has problems.");
    }

    /// <summary>The page of a list to serve.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="matches">Every matching item, in list order.</param>
    /// <param name="page">The page asked for, already validated.</param>
    /// <param name="pageSize">The page size asked for, already validated.</param>
    /// <returns>The items on the served page, the served page and the page size used.</returns>
    public static (List<T> Items, int Page, int PageSize) Slice<T>(IReadOnlyList<T> matches, int? page, int? pageSize)
    {
        var size = pageSize ?? DefaultPageSize;
        var lastPage = Math.Max(1, (matches.Count + size - 1) / size);
        var served = Math.Min(page ?? 1, lastPage);
        return ([.. matches.Skip((served - 1) * size).Take(size)], served, size);
    }
}
