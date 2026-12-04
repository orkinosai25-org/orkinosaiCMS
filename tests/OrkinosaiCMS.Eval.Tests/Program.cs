using OrkinosaiCMS.Core.Entities.Sites;
using OrkinosaiCMS.Core.Interfaces.Repositories;
using OrkinosaiCMS.Infrastructure.Repositories;
using OrkinosaiCMS.Modules.Abstractions;
using OrkinosaiCMS.Shared.DTOs;

var tests = new (string Name, Func<Task> Run)[]
{
    ("Add, find, and count", AddFindCount),
    ("Update and delete", UpdateDelete),
    ("Ranges and duplicate IDs", RangesAndDuplicates),
    ("Cancellation", Cancellation),
    ("Concurrent additions", ConcurrentAdditions),
    ("Linked DTO and module abstractions", SharedTypes)
};

var failures = 0;
foreach (var (name, run) in tests)
{
    try
    {
        await run();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failures++;
        Console.Error.WriteLine($"FAIL {name}: {ex}");
    }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} checks passed.");
return failures == 0 ? 0 : 1;

static async Task AddFindCount()
{
    IRepository<Site> repository = new InMemoryRepository<Site>();
    var first = await repository.AddAsync(new Site { Name = "First" });
    var second = await repository.AddAsync(new Site { Name = "Second", Id = 20 });
    Check(first.Id > 0 && second.Id == 20, "IDs assigned or preserved");
    Check(ReferenceEquals(await repository.GetByIdAsync(first.Id), first), "get by ID");
    Check(await repository.GetByIdAsync(100) is null, "missing ID");
    Check((await repository.FindAsync(site => site.Name.StartsWith("S"))).Single() == second, "find");
    Check(await repository.FirstOrDefaultAsync(site => site.Name == "First") == first, "first");
    Check(await repository.CountAsync() == 2 && await repository.CountAsync(site => site.Id == 20) == 1, "count");
    Check(await repository.AnyAsync(site => site.Name == "First"), "any");
    Check(await repository.FirstOrDefaultAsync(site => site.Name == "First" || int.Parse(site.Name) == 1) == first, "first short circuits");
    Check(await repository.AnyAsync(site => site.Name == "First" || int.Parse(site.Name) == 1), "any short circuits");
    var snapshot = await repository.GetAllAsync();
    await repository.AddAsync(new Site());
    Check(snapshot.Count() == 2, "collection snapshot");
}

static async Task UpdateDelete()
{
    var repository = new InMemoryRepository<Site>();
    var first = await repository.AddAsync(new Site { Name = "Before" });
    var second = await repository.AddAsync(new Site { Name = "Second" });
    repository.Update(new Site { Id = first.Id, Name = "After" });
    Check((await repository.GetByIdAsync(first.Id))?.Name == "After", "update");
    repository.UpdateRange(new[] { new Site { Id = second.Id, Name = "Updated" } });
    Check((await repository.GetByIdAsync(second.Id))?.Name == "Updated", "update range");
    var updated = (await repository.GetByIdAsync(first.Id))!;
    repository.Remove(updated);
    Check(updated.IsDeleted && await repository.GetByIdAsync(first.Id) is null, "soft delete");
    Check(await repository.CountAsync() == 1 && !await repository.AnyAsync(site => site.Id == first.Id), "deleted rows filtered");
    repository.HardDelete(updated);
    await repository.AddAsync(new Site { Id = first.Id });
    repository.RemoveRange(await repository.GetAllAsync());
    Check(await repository.CountAsync() == 0, "remove range");
}

static async Task RangesAndDuplicates()
{
    var repository = new InMemoryRepository<Site>();
    await repository.AddRangeAsync(new[] { new Site { Id = 1 }, new Site(), new Site { Id = 9 } });
    Check(await repository.CountAsync() == 3 && await repository.GetByIdAsync(2) is not null, "range IDs");
    await Throws<InvalidOperationException>(() => repository.AddAsync(new Site { Id = 1 }));
    ThrowsSync<InvalidOperationException>(() => repository.Update(new Site { Id = 42 }));
}

static async Task Cancellation()
{
    var repository = new InMemoryRepository<Site>();
    using var source = new CancellationTokenSource();
    source.Cancel();
    await Throws<OperationCanceledException>(() => repository.AddAsync(new Site(), source.Token));
    await Throws<OperationCanceledException>(() => repository.AddRangeAsync(Array.Empty<Site>(), source.Token));
    await Throws<OperationCanceledException>(() => repository.GetByIdAsync(1, source.Token));
    await Throws<OperationCanceledException>(() => repository.GetAllAsync(source.Token));
    await Throws<OperationCanceledException>(() => repository.FindAsync(_ => true, source.Token));
    await Throws<OperationCanceledException>(() => repository.FirstOrDefaultAsync(_ => true, source.Token));
    await Throws<OperationCanceledException>(() => repository.CountAsync(cancellationToken: source.Token));
    await Throws<OperationCanceledException>(() => repository.AnyAsync(_ => true, source.Token));
    Check(await repository.CountAsync() == 0, "cancelled write");
}

static async Task ConcurrentAdditions()
{
    var repository = new InMemoryRepository<Site>();
    var sites = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(() => repository.AddAsync(new Site()))));
    Check(sites.Select(site => site.Id).Distinct().Count() == 100, "unique concurrent IDs");
    Check(await repository.CountAsync() == 100, "concurrent count");
}

static Task SharedTypes()
{
    var dto = new CreateContentDto { Title = "Evaluation" };
    var module = new ModuleAttribute("example", "Example");
    Check(dto.ContentType == "HTML" && dto.Title == "Evaluation", "shared DTO");
    Check(module.Name == "example" && module.Category == "General", "module attribute");
    return Task.CompletedTask;
}

static void Check(bool condition, string name)
{
    if (!condition)
        throw new InvalidOperationException(name);
}

static void ThrowsSync<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}

static async Task Throws<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}.");
}
