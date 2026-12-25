using System.Globalization;
using C9CommsClock.Core;

namespace C9CommsClock.Service;

public sealed class CrowdVoteLedger
{
    private readonly object _sync = new();
    private Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private string? _sessionId;
    private RoundPhase _phase = RoundPhase.Idle;

    public void BeginRound(string sessionId, IReadOnlyList<string> callIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionId);
        ArgumentNullException.ThrowIfNull(callIds);
        if (callIds.Count == 0 || callIds.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("A round must have non-empty call IDs.", nameof(callIds));
        }

        lock (_sync)
        {
            _sessionId = sessionId;
            _phase = RoundPhase.Idle;
            _counts = callIds
                .Distinct(StringComparer.Ordinal)
                .ToDictionary(callId => callId, _ => 0, StringComparer.Ordinal);
        }
    }

    public void SetPhase(RoundPhase phase)
    {
        if (!Enum.IsDefined(phase))
        {
            throw new ArgumentOutOfRangeException(nameof(phase));
        }

        lock (_sync)
        {
            _phase = phase;
        }
    }

    public bool TryRecordVote(string sessionId, string callId)
    {
        if (string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(callId))
        {
            return false;
        }

        lock (_sync)
        {
            if (_phase != RoundPhase.Decision
                || !string.Equals(_sessionId, sessionId, StringComparison.Ordinal)
                || !_counts.TryGetValue(callId, out var currentCount)
                || currentCount == int.MaxValue)
            {
                return false;
            }

            _counts[callId] = currentCount + 1;
            return true;
        }
    }

    public IReadOnlyList<VoteTally> GetTally()
    {
        lock (_sync)
        {
            var total = _counts.Values.Aggregate(0L, (sum, count) => sum + count);
            return _counts
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => new VoteTally(
                    item.Key,
                    item.Value,
                    total == 0
                        ? "INSUFFICIENT DATA"
                        : ((double)item.Value / total).ToString("0.##%", CultureInfo.InvariantCulture)))
                .ToArray();
        }
    }

    public void ClearVotes()
    {
        lock (_sync)
        {
            foreach (var callId in _counts.Keys.ToArray())
            {
                _counts[callId] = 0;
            }
        }
    }
}