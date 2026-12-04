using System.Linq.Expressions;
using OrkinosaiCMS.Core.Common;
using OrkinosaiCMS.Core.Interfaces.Repositories;

namespace OrkinosaiCMS.Infrastructure.Repositories;

public sealed class InMemoryRepository<T> : IRepository<T> where T : BaseEntity
{
    private readonly Dictionary<int, T> _entities = new();
    private readonly object _sync = new();
    private int _nextId = 1;

    public Task<T?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            return Task.FromResult(_entities.TryGetValue(id, out var entity) && !entity.IsDeleted ? entity : null);
        }
    }

    public Task<IEnumerable<T>> GetAllAsync(CancellationToken cancellationToken = default)
        => FindAsync(_ => true, cancellationToken);

    public Task<IEnumerable<T>> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(predicate);
        var matches = predicate.Compile();
        lock (_sync)
        {
            return Task.FromResult<IEnumerable<T>>(_entities.Values.Where(entity => !entity.IsDeleted && matches(entity)).ToArray());
        }
    }

    public Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(predicate);
        var matches = predicate.Compile();
        lock (_sync)
        {
            return Task.FromResult(_entities.Values.FirstOrDefault(entity => !entity.IsDeleted && matches(entity)));
        }
    }

    public Task<T> AddAsync(T entity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(entity);
        lock (_sync)
        {
            if (entity.Id == 0)
            {
                while (_entities.ContainsKey(_nextId))
                    _nextId = checked(_nextId + 1);
                entity.Id = _nextId;
                _nextId = checked(_nextId + 1);
            }
            if (!_entities.TryAdd(entity.Id, entity))
                throw new InvalidOperationException($"An entity with ID {entity.Id} already exists.");
            return Task.FromResult(entity);
        }
    }

    public async Task AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default)
    {
        foreach (var entity in entities)
            await AddAsync(entity, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
    }

    public void Update(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        lock (_sync)
        {
            if (!_entities.ContainsKey(entity.Id))
                throw new InvalidOperationException($"An entity with ID {entity.Id} does not exist.");
            _entities[entity.Id] = entity;
        }
    }

    public void UpdateRange(IEnumerable<T> entities)
    {
        foreach (var entity in entities)
            Update(entity);
    }

    public void Remove(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        lock (_sync)
        {
            if (!_entities.ContainsKey(entity.Id))
                throw new InvalidOperationException($"An entity with ID {entity.Id} does not exist.");
            entity.IsDeleted = true;
            _entities[entity.Id] = entity;
        }
    }

    public void RemoveRange(IEnumerable<T> entities)
    {
        foreach (var entity in entities)
            Remove(entity);
    }

    public void HardDelete(T entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        lock (_sync)
        {
            _entities.Remove(entity.Id);
        }
    }

    public async Task<int> CountAsync(Expression<Func<T, bool>>? predicate = null, CancellationToken cancellationToken = default)
        => (await FindAsync(predicate ?? (_ => true), cancellationToken)).Count();

    public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(predicate);
        var matches = predicate.Compile();
        lock (_sync)
        {
            return Task.FromResult(_entities.Values.Any(entity => !entity.IsDeleted && matches(entity)));
        }
    }
}
