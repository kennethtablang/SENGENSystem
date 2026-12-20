/* For a table row that opens something: a click anywhere on it, or Tab to it and Enter or Space.
   Keys pressed on a button or checkbox inside the row belong to that control, not to the row. */
export function rowProps(open, className) {
    return {
        className: className ? `row-open ${className}` : 'row-open',
        tabIndex: 0,
        onClick: open,
        onKeyDown: event => {
            if (event.target !== event.currentTarget || (event.key !== 'Enter' && event.key !== ' ')) return;
            event.preventDefault(); // Space would scroll the page
            open();
        }
    };
}
