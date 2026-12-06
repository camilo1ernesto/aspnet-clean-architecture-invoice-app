// All test classes share one process-wide InMemory database (and its numbering counters), so they run
// one at a time; otherwise sends in one class would interleave with gap-free assertions in another.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
