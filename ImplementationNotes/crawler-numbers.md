# Crawler number selection

- **A seeded permutation, not rejection sampling.** `UniqueNumberAllocator` runs a counter through a
  balanced 4-round Feistel network keyed from the seed (SplitMix64). Each allocation is O(1), nothing is
  stored beyond the counter, and no number repeats. The old version drew random numbers against a
  `HashSet` of every number issued: slower as the range filled, unbounded memory, and no exit once full.
- **The range is 1 to 2^24 (16,777,216),** rounded up from the source material's 13,000,000 so the
  permutation covers it exactly and needs no cycle-walking. `valueBits` must be even (balanced halves).
- **Running out.** `TryAllocate` returns false once every number is issued. From then on the factory
  spawns a Crawler request without `SpawnFlags.Crawler`, and a skeleton flagged as a crawler before that
  has the flag cleared when it is built (`AssignCrawlerNumber`) and becomes a plain NPC. Crawlers already
  numbered keep theirs. The flag is cleared lazily at build rather than by a sweep at exhaustion: nothing
  else reads it on an unbuilt entity.
- **Save/load** will need to persist the counter alongside the seed; nothing restores it yet.
- The same session seed now gives different crawler numbers than before this change.
