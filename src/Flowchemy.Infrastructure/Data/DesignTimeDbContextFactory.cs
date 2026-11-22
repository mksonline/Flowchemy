using System.Diagnostics.CodeAnalysis;
using Flowchemy.Infrastructure.Workspaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Flowchemy.Infrastructure.Data;

/// <summary>Lets <c>dotnet tool run dotnet-ef migrations add …</c> build the model without the web host.</summary>
[ExcludeFromCodeCoverage(Justification = "Design-time entry point for dotnet-ef; it never runs in the app.")]
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<FlowchemyDbContext>
{
    /// <inheritdoc />
    public FlowchemyDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<FlowchemyDbContext>().UseSqlite("Data Source=design-time.db").Options, FixedWorkspaceContext.None);
}
