import text from '../../../../CHANGELOG.md?raw';

/* CHANGELOG.md as data for the Help page: released versions only, newest first, without the notes
   that are for whoever maintains the system. */

const HIDDEN = ['For maintainers'];

function readableDate(iso) {
    const [y, m, d] = iso.split('-').map(Number);
    return new Date(y, m - 1, d).toLocaleDateString('en-PH', { year: 'numeric', month: 'long', day: 'numeric' });
}

function parse(markdown) {
    const found = [];
    let group = null;
    for (const line of markdown.split(/\r?\n/)) {
        const release = line.match(/^## (\d+\.\d+\.\d+) - (\d{4}-\d{2}-\d{2})$/);
        if (release) {
            found.push({ version: release[1], date: readableDate(release[2]), groups: [] });
            group = null;
        } else if (found.length === 0) {
            continue; // the introduction and "Unreleased" come before the first version
        } else if (line.startsWith('### ')) {
            group = { title: line.slice(4).trim(), changes: [] };
            found.at(-1).groups.push(group);
        } else if (line.startsWith('- ') && group) {
            group.changes.push(line.slice(2).trim());
        }
    }
    return found.map(r => ({ ...r, groups: r.groups.filter(g => g.changes.length > 0 && !HIDDEN.includes(g.title)) }));
}

export const releases = parse(text);
