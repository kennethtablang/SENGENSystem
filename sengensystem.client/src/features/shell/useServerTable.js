import { useState } from 'react';
import { preferredPageSize } from '../settings/prefs';

/* Server-side filtering, sorting, and pagination for the work queues — the sibling of
   useTableControls, with the same surface so <Pagination {...t} /> and <SortHeader> are unchanged.

   Why two hooks. useTableControls does everything in the browser, which is right for a list that
   arrives whole: a term's subjects, a student's own requests. It is wrong for a queue, because the
   queue endpoints capped at 500 rows and the browser then filtered only what it had been given —
   so a record past row 500 was not on a later page, it was invisible, and the search box would
   say "no results" for a student who is in the database.

   The division of labour here: this hook owns page / pageSize / sort, the caller owns the fetch
   and the search box, and the server owns the truth about how many rows there are.

   Usage:
     const [search, setSearch] = useState('');
     const t = useServerTable({ rows: data?.users, total: data?.total, initialSort: { key: 'name', dir: 'asc' } });

     useEffect(() => { load(t.query); }, [t.queryKey, reload]);   // queryKey is a string, so no identity churn

     <TableSearch value={search} onChange={setSearch} />
     <SortHeader label="Name" sortKey="name" sort={t.sort} onSort={t.toggleSort} />
     {t.pageRows.map(...)}
     <Pagination {...t} />

   Pass the *applied* search (debounced, or committed on Enter) rather than the raw input, so a
   keystroke is not a round trip. */

export { PAGE_SIZES } from './useTableControls';

const EMPTY = [];

export function useServerTable({
    rows, total, initialSort = null, initialPageSize = 25, search = ''
} = {}) {
    const [sort, setSort] = useState(initialSort); // { key, dir: 'asc' | 'desc' } | null
    // The Settings page's "Rows per page" wins over the table's own default when it is set.
    const [pageSize, setPageSize] = useState(() => preferredPageSize() ?? initialPageSize);
    const [page, setPage] = useState(1);

    /* Narrowing the list, reordering it, or reflowing the pages all invalidate the current page
       number — page 7 of the old result set means nothing in the new one. Reset during render
       (React's "adjust state when a prop changes" pattern) so the fetch below goes out with the
       corrected page rather than fetching page 7 and then immediately fetching page 1. */
    const resetKey = `${search}\u0000${pageSize}\u0000${sort?.key ?? ''}\u0000${sort?.dir ?? ''}`;
    const [seenReset, setSeenReset] = useState(resetKey);
    if (seenReset !== resetKey) {
        setSeenReset(resetKey);
        if (page !== 1) setPage(1);
    }

    const totalRows = Number.isFinite(total) ? total : 0;
    const pageCount = Math.max(1, Math.ceil(totalRows / pageSize));
    // The server clamps this too; mirroring it here keeps the pager honest between the click and
    // the response landing, so "Page 9 / 3" is never on screen.
    const current = Math.min(page, pageCount);
    const start = (current - 1) * pageSize;

    /* A plain two-way toggle: a new column starts ascending, and each click on the sorted column
       flips its direction. There is no third "unsorted" click: it put the table back in its default
       order (often newest first), so a click could look as if it had done nothing. */
    function toggleSort(key) {
        setSort(prev => ({ key, dir: prev?.key === key && prev.dir === 'asc' ? 'desc' : 'asc' }));
    }

    return {
        pageRows: rows?.length ? rows : EMPTY,
        sort,
        toggleSort,
        page: current,
        setPage,
        pageCount,
        pageSize,
        setPageSize,
        total: totalRows,
        rangeStart: totalRows === 0 ? 0 : start + 1,
        rangeEnd: Math.min(start + pageSize, totalRows),

        /* What to send to the API. */
        query: {
            page: current,
            pageSize,
            sortKey: sort?.key ?? null,
            sortDir: sort?.dir ?? null,
            search
        },
        /* A primitive for the effect's dependency list — `query` is a fresh object every render,
           so depending on it directly would refetch in a loop. */
        queryKey: `${current}\u0000${pageSize}\u0000${sort?.key ?? ''}\u0000${sort?.dir ?? ''}\u0000${search}`
    };
}

/* Turn the hook's query into the query-string parameters every paged endpoint understands. Kept
   here so the twelve api.js modules do not each invent their own parameter names. */
export function pageParams({ page, pageSize, sortKey, sortDir, search } = {}) {
    const params = new URLSearchParams();
    if (page) params.set('page', page);
    if (pageSize) params.set('pageSize', pageSize);
    if (sortKey) params.set('sort', sortKey);
    if (sortDir) params.set('dir', sortDir);
    if (search) params.set('search', search);
    return params;
}
