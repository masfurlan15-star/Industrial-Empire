namespace IndustrialEmpire.Core.Hydraulics;

/// <summary>
/// Pure .NET sparse symmetric positive-definite (SPD) direct linear solver using
/// Reverse Cuthill-McKee (RCM) fill-reducing permutation + Timothy Davis's textbook
/// sparse symbolic/numeric LDL^T factorization (SIAM 2006, Direct Methods for Sparse Linear Systems).
///
/// Key properties:
/// - Zero dense N x N matrices allocated.
/// - Deterministic floating-point evaluation order.
/// - Reusable symbolic pattern & numeric buffers (zero GC pressure across GGA iterations).
/// - Explicitly detects non-positive-definite or singular systems without producing NaN.
/// </summary>
public sealed class SparseLdltSolver
{
    private int _n;
    private int[] _perm = [];       // perm[newIdx] = oldIdx
    private int[] _invPerm = [];    // invPerm[oldIdx] = newIdx

    // Upper-triangular CSC storage of permuted A (including diagonal)
    private int[] _ap = [];
    private int[] _ai = [];
    private double[] _ax = [];

    // Symbolic LDL^T structures
    private int[] _parent = [];
    private int[] _lnz = [];
    private int[] _lp = [];
    private int[] _li = [];
    private double[] _lx = [];
    private double[] _d = [];

    // Numeric workspace (reused every solve)
    private int[] _flag = [];
    private int[] _pattern = [];
    private double[] _y = [];
    private double[] _rhsPerm = [];
    private double[] _solPerm = [];

    public int Dimension => _n;
    public int FactorNonZeros => _li.Length;

    /// <summary>
    /// Builds the sparse sparsity pattern (with RCM fill-reducing ordering) and runs symbolic LDL^T once
    /// for a fixed active graph topology of unknown nodes.
    /// </summary>
    public void AnalyzeStructure(int n, ReadOnlySpan<(int Row, int Col)> undirectedEdges)
    {
        if (n <= 0)
        {
            _n = 0;
            return;
        }

        _n = n;

        // 1. Build undirected adjacency list for RCM ordering
        List<int>[] adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>(4);

        for (int e = 0; e < undirectedEdges.Length; e++)
        {
            int u = undirectedEdges[e].Row;
            int v = undirectedEdges[e].Col;
            if (u == v || u < 0 || v < 0 || u >= n || v >= n) continue;
            if (!adj[u].Contains(v)) adj[u].Add(v);
            if (!adj[v].Contains(u)) adj[v].Add(u);
        }

        for (int i = 0; i < n; i++) adj[i].Sort();

        ComputeReverseCuthillMcKee(n, adj, out _perm, out _invPerm);

        // 2. Build upper-triangular CSC sparsity pattern of P^T * A * P (sorted rows per column, incl. diagonal)
        List<int>[] upperCols = new List<int>[n];
        for (int c = 0; c < n; c++) upperCols[c] = new List<int>(4) { c };

        for (int oldU = 0; oldU < n; oldU++)
        {
            int newU = _invPerm[oldU];
            List<int> neighbors = adj[oldU];
            for (int k = 0; k < neighbors.Count; k++)
            {
                int oldV = neighbors[k];
                if (oldV <= oldU) continue;
                int newV = _invPerm[oldV];
                int r = newU < newV ? newU : newV;
                int c = newU < newV ? newV : newU;
                upperCols[c].Add(r);
            }
        }

        _ap = new int[n + 1];
        int nnzA = 0;
        for (int c = 0; c < n; c++)
        {
            upperCols[c].Sort();
            _ap[c] = nnzA;
            nnzA += upperCols[c].Count;
        }
        _ap[n] = nnzA;

        _ai = new int[nnzA];
        _ax = new double[nnzA];
        int pos = 0;
        for (int c = 0; c < n; c++)
        {
            List<int> col = upperCols[c];
            for (int k = 0; k < col.Count; k++) _ai[pos++] = col[k];
        }

        // 3. Symbolic LDL^T (Davis ldl_symbolic)
        _parent = new int[n];
        _lnz = new int[n];
        _flag = new int[n];
        _pattern = new int[n];
        _y = new double[n];
        _d = new double[n];
        _rhsPerm = new double[n];
        _solPerm = new double[n];
        _lp = new int[n + 1];

        for (int k = 0; k < n; k++)
        {
            _parent[k] = -1;
            _flag[k] = k;
            _lnz[k] = 0;
            int p2 = _ap[k + 1];
            for (int p = _ap[k]; p < p2; p++)
            {
                int i = _ai[p];
                if (i < k)
                {
                    for (; _flag[i] != k; i = _parent[i])
                    {
                        if (_parent[i] == -1) _parent[i] = k;
                        _lnz[i]++;
                        _flag[i] = k;
                    }
                }
            }
        }

        int nnzL = 0;
        for (int k = 0; k < n; k++)
        {
            _lp[k] = nnzL;
            nnzL += _lnz[k];
        }
        _lp[n] = nnzL;

        _li = new int[nnzL];
        _lx = new double[nnzL];
    }

    public void ClearValues()
    {
        Array.Clear(_ax, 0, _ax.Length);
    }

    /// <summary>
    /// Adds a value into the symmetric matrix entry (oldRow, oldCol) using upper-triangular permuted storage.
    /// For off-diagonal symmetric updates, call once per unordered pair (u, v); internally maps to upper triangle.
    /// </summary>
    public void AddSymmetricEntry(int oldRow, int oldCol, double value)
    {
        int r = _invPerm[oldRow];
        int c = _invPerm[oldCol];
        if (r > c) (r, c) = (c, r);

        int lo = _ap[c];
        int hi = _ap[c + 1] - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            int rowAtMid = _ai[mid];
            if (rowAtMid == r)
            {
                _ax[mid] += value;
                return;
            }
            if (rowAtMid < r) lo = mid + 1;
            else hi = mid - 1;
        }

        throw new InvalidOperationException($"Sparse entry ({oldRow}, {oldCol}) not present in analyzed sparsity pattern.");
    }

    /// <summary>
    /// Runs numeric LDL^T factorization and solves A * x = b without heap allocations.
    /// Returns false if A is numerically singular or non-positive-definite.
    /// </summary>
    public bool FactorizeAndSolve(ReadOnlySpan<double> rhs, Span<double> solution, double minPivot = 1.0e-18)
    {
        if (_n == 0) return true;

        int n = _n;
        for (int k = 0; k < n; k++)
        {
            _y[k] = 0.0;
            int top = n;
            _flag[k] = k;
            _lnz[k] = 0;
            int p2 = _ap[k + 1];
            for (int p = _ap[k]; p < p2; p++)
            {
                int i = _ai[p];
                if (i <= k)
                {
                    _y[i] += _ax[p];
                    int len = 0;
                    for (; _flag[i] != k; i = _parent[i])
                    {
                        _pattern[len++] = i;
                        _flag[i] = k;
                    }
                    while (len > 0)
                    {
                        _pattern[--top] = _pattern[--len];
                    }
                }
            }

            double dVal = _y[k];
            _y[k] = 0.0;

            for (; top < n; top++)
            {
                int i = _pattern[top];
                double yi = _y[i];
                _y[i] = 0.0;
                int pEnd = _lp[i] + _lnz[i];
                for (int p = _lp[i]; p < pEnd; p++)
                {
                    _y[_li[p]] -= _lx[p] * yi;
                }
                double lki = yi / _d[i];
                dVal -= lki * yi;
                _li[pEnd] = k;
                _lx[pEnd] = lki;
                _lnz[i]++;
            }

            if (!double.IsFinite(dVal) || dVal <= minPivot)
            {
                return false;
            }

            _d[k] = dVal;
        }

        // Permute RHS: rhsPerm[newIdx] = rhs[perm[newIdx]]
        for (int i = 0; i < n; i++)
        {
            _solPerm[i] = rhs[_perm[i]];
        }

        // Forward solve: L * z = rhsPerm
        for (int j = 0; j < n; j++)
        {
            double xj = _solPerm[j];
            int p2 = _lp[j + 1];
            for (int p = _lp[j]; p < p2; p++)
            {
                _solPerm[_li[p]] -= _lx[p] * xj;
            }
        }

        // Diagonal solve: D * w = z
        for (int j = 0; j < n; j++)
        {
            _solPerm[j] /= _d[j];
        }

        // Backward solve: L^T * y = w
        for (int j = n - 1; j >= 0; j--)
        {
            double xj = _solPerm[j];
            int p2 = _lp[j + 1];
            for (int p = _lp[j]; p < p2; p++)
            {
                xj -= _lx[p] * _solPerm[_li[p]];
            }
            _solPerm[j] = xj;
        }

        // Unpermute solution: solution[perm[newIdx]] = solPerm[newIdx]
        for (int i = 0; i < n; i++)
        {
            double v = _solPerm[i];
            if (!double.IsFinite(v)) return false;
            solution[_perm[i]] = v;
        }

        return true;
    }

    private static void ComputeReverseCuthillMcKee(int n, List<int>[] adj, out int[] perm, out int[] invPerm)
    {
        bool[] visited = new bool[n];
        int[] order = new int[n];
        int count = 0;
        Queue<int> queue = new(n);

        // Deterministic node-degree order for disconnected sub-structures
        int[] degreeOrder = new int[n];
        for (int i = 0; i < n; i++) degreeOrder[i] = i;
        Array.Sort(degreeOrder, (a, b) =>
        {
            int cmp = adj[a].Count.CompareTo(adj[b].Count);
            return cmp != 0 ? cmp : a.CompareTo(b);
        });

        for (int s = 0; s < n; s++)
        {
            int start = degreeOrder[s];
            if (visited[start]) continue;

            visited[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                int u = queue.Dequeue();
                order[count++] = u;

                List<int> neighbors = adj[u];
                // Sort unvisited neighbors by ascending degree (tie-break by index for strict determinism)
                if (neighbors.Count > 1)
                {
                    neighbors.Sort((a, b) =>
                    {
                        int cmp = adj[a].Count.CompareTo(adj[b].Count);
                        return cmp != 0 ? cmp : a.CompareTo(b);
                    });
                }

                for (int k = 0; k < neighbors.Count; k++)
                {
                    int v = neighbors[k];
                    if (!visited[v])
                    {
                        visited[v] = true;
                        queue.Enqueue(v);
                    }
                }
            }
        }

        // Reverse for RCM
        perm = new int[n];
        invPerm = new int[n];
        for (int i = 0; i < n; i++)
        {
            int oldIdx = order[n - 1 - i];
            perm[i] = oldIdx;
            invPerm[oldIdx] = i;
        }
    }
}
