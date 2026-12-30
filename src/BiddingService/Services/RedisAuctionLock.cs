using StackExchange.Redis;

namespace BiddingService.Services;

public sealed class RedisAuctionLock
{
    private static readonly LuaScript ReleaseScript = LuaScript.Prepare(@"
        if redis.call('get', @key) == @value then
            return redis.call('del', @key)
        else
            return 0
        end");

    private readonly IConnectionMultiplexer _redis;

    public RedisAuctionLock(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task<IAsyncDisposable?> TryAcquireAsync(Guid auctionId, TimeSpan ttl)
    {
        var db = _redis.GetDatabase();
        var key = $"bid-lock:{auctionId}";
        var token = Guid.NewGuid().ToString("N");
        var acquired = await db.StringSetAsync(key, token, ttl, When.NotExists);
        return acquired ? new RedisLockHandle(db, key, token) : null;
    }

    private sealed class RedisLockHandle : IAsyncDisposable
    {
        private readonly IDatabase _db;
        private readonly string _key;
        private readonly string _token;

        public RedisLockHandle(IDatabase db, string key, string token)
        {
            _db = db;
            _key = key;
            _token = token;
        }

        public async ValueTask DisposeAsync()
        {
            await _db.ScriptEvaluateAsync(ReleaseScript, new { key = (RedisKey)_key, value = _token });
        }
    }
}
