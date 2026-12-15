import { useState } from 'react';
import SetupModal from './SetupModal';
import { notifySuccess, notifyError } from '../shell/notify';
import { confirmDelete } from '../shell/confirm';
import { createRoom, updateRoom, deleteRoom } from './api';

// A room is one of three things, and which one is a hard scheduling constraint: laboratory
// hours can only be plotted in the laboratory their subject requires, and lecture hours only
// in a lecture room. STI Alaminos has one Computer Lab and one Kitchen Lab.
const roomKinds = [
    { value: 'LectureRoom', label: 'Lecture room', hint: 'Ordinary classroom — lecture hours only.' },
    { value: 'ComputerLaboratory', label: 'Computer laboratory', hint: 'Required by ITP laboratory subjects.' },
    { value: 'KitchenLaboratory', label: 'Kitchen laboratory', hint: 'Required by HRA/HRS laboratory subjects.' }
];

export default function RoomModal({ record, buildings, defaultBuildingId, onClose, onChanged }) {
    const isCreate = !record;
    const [form, setForm] = useState(isCreate
        ? { name: '', capacity: '', kind: 'LectureRoom', buildingId: defaultBuildingId || '' }
        : { name: record.name, capacity: String(record.capacity), kind: record.kind, buildingId: record.buildingId || '' });
    const [fieldErrors, setFieldErrors] = useState({});
    const [error, setError] = useState('');
    const [saving, setSaving] = useState(false);
    const [busy, setBusy] = useState(false);

    const set = (f) => (e) => setForm(prev => ({ ...prev, [f]: e.target.value }));
    const err = (name) => fieldErrors[name]?.[0];

    function payload() {
        return {
            name: form.name,
            capacity: form.capacity === '' ? null : Number(form.capacity),
            kind: form.kind,
            buildingId: form.buildingId || null
        };
    }

    async function save(e) {
        e.preventDefault();
        setError(''); setFieldErrors({}); setSaving(true);
        try {
            if (isCreate) await createRoom(payload());
            else await updateRoom(record.id, payload());
            notifySuccess(isCreate ? 'Room created.' : 'Room updated.');
            onChanged(); onClose();
        } catch (ex) {
            notifyError(ex.message);
            setFieldErrors(ex.fieldErrors || {});
            if (!ex.fieldErrors || Object.keys(ex.fieldErrors).length === 0) setError(ex.message);
        } finally { setSaving(false); }
    }

    async function remove() {
        if (!(await confirmDelete(`room “${record.name}”`))) return;
        setError(''); setBusy(true);
        try { await deleteRoom(record.id); notifySuccess(`Room “${record.name}” deleted.`); onChanged(); onClose(); }
        catch (ex) { setError(ex.message); notifyError(ex.message); setBusy(false); }
    }

    const footer = (
        <>
            {!isCreate && (
                <button type="button" className="btn btn-danger setup-foot-spacer" disabled={busy} onClick={remove}>
                    Delete
                </button>
            )}
            <button type="button" className="btn btn-ghost" onClick={onClose}>Cancel</button>
            <button type="submit" form="room-form" className="btn btn-primary" disabled={saving}>
                {saving && <span className="spinner" aria-hidden="true" />}
                {saving ? 'Saving…' : isCreate ? 'Create' : 'Save changes'}
            </button>
        </>
    );

    return (
        <SetupModal title={isCreate ? 'New room' : 'Edit room'} onClose={onClose} footer={footer}>
            {error && <div className="alert" role="alert">{error}</div>}
            <form id="room-form" onSubmit={save} noValidate>
                <div className="field">
                    <label htmlFor="room-name">Name</label>
                    <input id="room-name" value={form.name} onChange={set('name')} autoComplete="off" placeholder="Room 301" />
                    {err('name') && <p className="field-error">{err('name')}</p>}
                </div>
                <div className="field">
                    <label htmlFor="room-building">Building</label>
                    <select id="room-building" value={form.buildingId} onChange={set('buildingId')}>
                        <option value="">Select a building…</option>
                        {buildings.map(b => <option key={b.id} value={b.id}>{b.name}</option>)}
                    </select>
                    {err('buildingId') && <p className="field-error">{err('buildingId')}</p>}
                </div>
                <div className="field">
                    <label htmlFor="room-cap">Capacity</label>
                    <input id="room-cap" type="number" min="1" value={form.capacity} onChange={set('capacity')} placeholder="40" />
                    {err('capacity') && <p className="field-error">{err('capacity')}</p>}
                </div>
                <div className="field">
                    <label htmlFor="room-kind">Room type</label>
                    <select id="room-kind" value={form.kind} onChange={set('kind')}>
                        {roomKinds.map(k => <option key={k.value} value={k.value}>{k.label}</option>)}
                    </select>
                    <p className="field-hint">{roomKinds.find(k => k.value === form.kind)?.hint}</p>
                    {err('kind') && <p className="field-error">{err('kind')}</p>}
                </div>
            </form>
        </SetupModal>
    );
}
