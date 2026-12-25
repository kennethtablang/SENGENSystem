import { useEffect, useMemo, useState } from 'react';
import BuildingModal from './BuildingModal';
import RoomModal from './RoomModal';
import { TableSearch } from '../shell/tableControls';
import { listBuildings, listRooms } from './api';
import { rowProps } from '../shell/rowProps';
import './academic.css';

// Buildings and rooms on one page: each building is a section listing the rooms inside it, with
// its own "Add room" button, so a room is always created and read in the building it belongs to.
// The two edit forms are the same ones the separate pages used.

const byName = (a, b) => a.name.localeCompare(b.name, undefined, { numeric: true, sensitivity: 'base' });

export default function BuildingsRoomsPage() {
    const [buildings, setBuildings] = useState([]);
    const [rooms, setRooms] = useState([]);
    const [search, setSearch] = useState('');
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState(null);
    const [reload, setReload] = useState(0);
    const [buildingModal, setBuildingModal] = useState(null);
    const [roomModal, setRoomModal] = useState(null); // { record } or { buildingId } for a new room
    const [collapsed, setCollapsed] = useState(() => new Set());

    useEffect(() => {
        let active = true;
        (async () => {
            setLoading(true); setError(null);
            try {
                const [b, r] = await Promise.all([listBuildings(), listRooms()]);
                if (!active) return;
                setBuildings(b.buildings);
                setRooms(r.rooms);
            } catch (err) { if (active) setError(err.message); }
            finally { if (active) setLoading(false); }
        })();
        return () => { active = false; };
    }, [reload]);

    const refresh = () => setReload(r => r + 1);

    // The filter matches a building by name or code (then all its rooms show), or a room by name
    // or type (then only the matching rooms of that building show).
    const groups = useMemo(() => {
        const q = search.trim().toLowerCase();
        const has = (v) => (v || '').toLowerCase().includes(q);
        const list = [...buildings].sort(byName).map(b => ({ building: b, rooms: rooms.filter(r => r.buildingId === b.id) }));
        const loose = rooms.filter(r => !r.buildingId || !buildings.some(b => b.id === r.buildingId));
        if (loose.length) list.push({ building: null, rooms: loose });
        return list
            .map(g => {
                const sorted = [...g.rooms].sort(byName);
                if (!q) return { ...g, shown: sorted };
                const buildingHit = g.building && (has(g.building.name) || has(g.building.code));
                return { ...g, shown: buildingHit ? sorted : sorted.filter(r => has(r.name) || has(r.kindLabel)), buildingHit };
            })
            .filter(g => !q || g.buildingHit || g.shown.length > 0);
    }, [buildings, rooms, search]);

    const toggle = (id) => setCollapsed(prev => {
        const next = new Set(prev);
        if (next.has(id)) next.delete(id); else next.add(id);
        return next;
    });

    const labs = rooms.filter(r => r.isLaboratory).length;

    return (
        <div className="setup-page">
            <header className="setup-head">
                <div>
                    <h2>Buildings &amp; rooms</h2>
                    <p className="setup-sub">
                        Each building lists the rooms inside it. Capacity and room type are hard constraints in the
                        scheduling engine: a subject’s laboratory hours can only be plotted in the laboratory it requires.
                    </p>
                </div>
                <div className="setup-controls">
                    <TableSearch value={search} onChange={setSearch} placeholder="Filter building or room…" />
                    <button className="btn btn-primary btn-sm" type="button" onClick={() => setBuildingModal({})}>
                        New building
                    </button>
                </div>
            </header>

            {error && <div className="alert" role="alert">{error}</div>}

            {!loading && buildings.length > 0 && (
                <p className="bldg-summary">
                    {buildings.length} {buildings.length === 1 ? 'building' : 'buildings'} · {rooms.length} {rooms.length === 1 ? 'room' : 'rooms'}
                    {' '}({labs} {labs === 1 ? 'laboratory' : 'laboratories'})
                </p>
            )}

            {loading ? (
                <p className="setup-empty"><span className="loading-later">Loading…</span></p>
            ) : buildings.length === 0 && rooms.length === 0 ? (
                <p className="setup-empty">No buildings yet. Create a building first, then add its rooms.</p>
            ) : groups.length === 0 ? (
                <p className="setup-empty">No buildings or rooms match your filter.</p>
            ) : (
                <div className="bldg-list">
                    {groups.map(({ building, rooms: all, shown }) => {
                        const id = building?.id ?? 'none';
                        const open = !collapsed.has(id) || search.trim() !== '';
                        return (
                            <section key={id} className="card bldg-card">
                                <header className="bldg-card-head">
                                    <button type="button" className="bldg-toggle" aria-expanded={open}
                                        onClick={() => toggle(id)}>
                                        <span className="bldg-caret" aria-hidden="true">{open ? '▾' : '▸'}</span>
                                        <span className="bldg-name">{building ? building.name : 'No building'}</span>
                                        {building?.code && <span className="chip chip-muted">{building.code}</span>}
                                        <span className="bldg-count">
                                            {all.length} {all.length === 1 ? 'room' : 'rooms'}
                                        </span>
                                    </button>
                                    {building && (
                                        <div className="bldg-actions">
                                            <button type="button" className="btn btn-ghost btn-sm"
                                                onClick={() => setBuildingModal(building)}>
                                                Edit building
                                            </button>
                                            <button type="button" className="btn btn-primary btn-sm"
                                                onClick={() => setRoomModal({ buildingId: building.id })}>
                                                Add room
                                            </button>
                                        </div>
                                    )}
                                </header>
                                {open && (shown.length === 0 ? (
                                    <p className="bldg-empty">No rooms in this building yet.</p>
                                ) : (
                                    <table className="setup-table bldg-rooms">
                                        <thead>
                                            <tr>
                                                <th scope="col">Room</th>
                                                <th scope="col" className="setup-num">Capacity</th>
                                                <th scope="col">Type</th>
                                            </tr>
                                        </thead>
                                        <tbody>
                                            {shown.map(r => (
                                                <tr key={r.id} {...rowProps(() => setRoomModal({ record: r }), 'setup-row')}>
                                                    <td><strong>{r.name}</strong></td>
                                                    <td className="setup-num">{r.capacity}</td>
                                                    <td>
                                                        <span className={`chip ${r.isLaboratory ? 'chip-lab' : 'chip-muted'}`}>
                                                            {r.kindLabel}
                                                        </span>
                                                    </td>
                                                </tr>
                                            ))}
                                        </tbody>
                                    </table>
                                ))}
                            </section>
                        );
                    })}
                </div>
            )}

            {buildingModal && (
                <BuildingModal
                    record={buildingModal.id ? buildingModal : null}
                    onClose={() => setBuildingModal(null)}
                    onChanged={refresh}
                />
            )}
            {roomModal && (
                <RoomModal
                    record={roomModal.record ?? null}
                    buildings={buildings}
                    defaultBuildingId={roomModal.buildingId ?? ''}
                    onClose={() => setRoomModal(null)}
                    onChanged={refresh}
                />
            )}
        </div>
    );
}
