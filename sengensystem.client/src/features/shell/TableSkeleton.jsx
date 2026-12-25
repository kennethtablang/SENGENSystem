/* What a staff table shows while its first rows load: the same card and row height as the table
   (reg-table), with grey bars where the text will be, so nothing jumps when the rows arrive. It
   stays invisible for --delay-loading (motion.css), so a quick load never flashes it. Still, with
   no shimmer: a waiting screen should be calm. Screen readers hear "Loading" once. */
const WIDTHS = [72, 54, 88, 46, 64, 38, 58, 50];

export function TableSkeleton({ columns = 6, rows = 6 }) {
    return (
        <div className="card reg-table-wrap table-skeleton loading-later" role="status" aria-label="Loading">
            <table className="reg-table" aria-hidden="true">
                <thead>
                    <tr>{Array.from({ length: columns }, (_, c) => <th key={c}><span className="skeleton-bar is-head" /></th>)}</tr>
                </thead>
                <tbody>
                    {Array.from({ length: rows }, (_, r) => (
                        <tr key={r}>
                            {Array.from({ length: columns }, (_, c) => (
                                <td key={c}><span className="skeleton-bar" style={{ width: `${WIDTHS[(r + c * 3) % WIDTHS.length]}%` }} /></td>
                            ))}
                        </tr>
                    ))}
                </tbody>
            </table>
        </div>
    );
}
