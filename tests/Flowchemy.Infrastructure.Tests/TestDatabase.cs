using Flowchemy.Infrastructure.Data;
using Flowchemy.Infrastructure.Workspaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Flowchemy.Infrastructure.Tests;

/// <summary>An in-memory SQLite database with the real migrations applied; it lives as long as the test.</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDatabase()
    {
        _connection.Open();
        using var db = CreateContext(null);
        db.Database.Migrate();
    }

    public DbContextOptions<FlowchemyDbContext> Options => new DbContextOptionsBuilder<FlowchemyDbContext>().UseSqlite(_connection).Options;

    public FlowchemyDbContext CreateContext(Guid? workspaceId) => new(Options, new FixedWorkspaceContext(workspaceId));

    public Guid AddWorkspace(string name = "Test")
    {
        using var db = CreateContext(null);
        var workspace = new Workspace { Id = Guid.NewGuid(), Name = name, CreatedAt = new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc) };
        db.Workspaces.Add(workspace);
        db.SaveChanges();
        return workspace.Id;
    }

    public Project AddProject(Guid workspaceId, string name = "Hello World")
    {
        using var db = CreateContext(workspaceId);
        var project = new Project { Id = Guid.NewGuid(), Name = name };
        db.Projects.Add(project);
        db.SaveChanges();
        return project;
    }

    public void Dispose() => _connection.Dispose();
}
