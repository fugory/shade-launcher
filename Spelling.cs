// Bounded prefix edit search. Only branch at a mismatch, with at most two
// edits. Return a smaller cost for adjacent swaps, and prefer matching the
// entire term.
static class Spelling
{
    const int Miss = 100;
    static int Cost(string q, string term, int i, int j, int budget)
    {
        while (i < q.Length && j < term.Length && q[i] == term[j])
        {
            i++;
            j++;
        }
        if (i == q.Length)
            return j == term.Length ? 0 : 1;
        if (budget == 0 || q.Length - i > term.Length - j + budget)
            return Miss;
        int best = Miss;
        if (i + 1 < q.Length && j + 1 < term.Length && q[i] == term[j + 1] && q[i + 1] == term[j])
            best = 4 + Cost(q, term, i + 2, j + 2, budget - 1);
        if (q.Length == 3)
            return best;
        int other = Cost(q, term, i + 1, j, budget - 1);
        if (j < term.Length)
        {
            other = System.Math.Min(other, Cost(q, term, i + 1, j + 1, budget - 1));
            other = System.Math.Min(other, Cost(q, term, i, j + 1, budget - 1));
        }
        return System.Math.Min(best, 6 + other);
    }
    public static int Score(Entry app, string q)
    {
        int budget = q.Length >= 7 ? 2 : 1;
        int best = Miss;
        foreach (string term in app.spellTerms)
        {
            if (term.Length < q.Length - budget)
                continue;
            best = System.Math.Min(best, Cost(q, term, 0, 0, budget));
        }
        return Miss - best;
    }
}
