"""
Generates the official-curriculum seeder for SSMS from the Program_Curriculum workbooks:

    deploy/seed-curriculum.sql          run in SSMS

Usage (from the repo root; needs openpyxl):
    python deploy/make-curriculum-seeder.py                     # every Program_Curriculum*.xlsx in assets
    python deploy/make-curriculum-seeder.py path/to/one.xlsx    # only these workbooks

It stops with an error, writing nothing, if a term's units don't add up to the workbook's own total
row, a pre/co-requisite names a subject that isn't in the program, or a component is unknown.

How the workbook maps to SEN-GEN:
    Code            Subject Area + Catalog No ("INTE" + "1018" = INTE1018), as on the school's
                    Confirmation of Faculty Loading form.
    Hours           Not in the workbook. One unit = one contact hour, and the laboratory part of a
                    lecture-laboratory subject is one 3-hour meeting. The loading form shows this
                    for INTE1018 (5 units: 2 h lec + 3 h lab) and STIC1004 (3 units: 3 h lab).
    Laboratory      SEN-GEN has two kinds. Culinary, Bar & Dining and Housekeeping use the kitchen.
    Summer term     SEN-GEN has no summer term: placed in the same year's Second Semester.
    OJT             Marked as the program's OJT subject. 1 weekly hour, the least the app accepts,
                    so a practicum barely uses a room.
    NSTP lists      "NSTP 1/2 Course List" (CWTS, LTS, ROTC) are the choices behind the NSTP subject
                    already in the term, not extra subjects. Left out.
    "A / B"         A is the prerequisite, B the co-requisite. Where two subjects of one term name
                    each other, only A's side is stored: stored both ways, enlistment would refuse
                    each one until the other is held, so nobody could take either.
"""
import glob
import os
import re
import sys

from openpyxl import load_workbook

HERE = os.path.dirname(os.path.abspath(__file__))
ASSETS = os.path.join(HERE, '..', 'sengensystem.client', 'src', 'assets')

PROGRAM_NAMES = {  # used only when the database has no curriculum for the program yet
    'ITP': '2-yr Information Technology Program',
    'HRA': '3-yr Hotel and Restaurant Administration',
    'HRS': '2-yr Hospitality and Restaurant Services',
}
YEARS = {'First': 1, 'Second': 2, 'Third': 3}
TERMS = {'First': 'FirstSemester', 'Second': 'SecondSemester', 'Summer': 'SecondSemester'}
LAB_KINDS = {
    'Computer Laboratory': 'ComputerLaboratory',
    'Culinary Lab': 'KitchenLaboratory',
    'Bar & Dining Lab': 'KitchenLaboratory',
    'Housekeeping Lab': 'KitchenLaboratory',
}
LAB_MEETING_HOURS = 3
OJT_WEEKLY_HOURS = 1

TERM_HEADING = re.compile(r'^\w+-\d+-\d+ (First|Second|Third) Year, (First|Second|Summer) Term$')


def delivery(component, units):
    """(delivery, lecture hours, laboratory hours, laboratory kind, is OJT) for a Component cell."""
    if component == 'OJT':
        return 'LectureOnly', OJT_WEEKLY_HOURS, 0, None, 1
    if component in ('General Lecture', 'Major Lecture', 'NSTP'):
        return 'LectureOnly', units, 0, None, 0
    if component in LAB_KINDS:
        return 'LaboratoryOnly', 0, units, LAB_KINDS[component], 0
    lecture, _, lab = component.partition(', ')
    if lecture == 'Major Lec' and lab in LAB_KINDS and units > LAB_MEETING_HOURS:
        return 'LectureLaboratory', units - LAB_MEETING_HOURS, LAB_MEETING_HOURS, LAB_KINDS[lab], 0
    raise ValueError(f'unknown component "{component}" ({units} units)')


def read(path):
    """One workbook -> (program, subjects, edges), where an edge is (dependent, prerequisite)."""
    rows = [[re.sub(r'\s+', ' ', str(c)).strip() if c is not None else '' for c in row]
            for row in load_workbook(path, data_only=True).active.iter_rows(values_only=True)]
    program = rows[1][0].split('-')[0]
    if program not in PROGRAM_NAMES:
        raise ValueError(f'unknown program "{rows[1][0]}"')

    subjects, year, term, nstp_choices, total = [], None, None, False, 0
    for row in rows[2:]:
        first, units = row[0], row[6]
        if heading := TERM_HEADING.match(first):
            year, term, nstp_choices, total = YEARS[heading[1]], heading[2], False, 0
        elif first.startswith('NSTP') and first.endswith('Course List'):
            nstp_choices, total = True, 0
        elif re.fullmatch(r'\d{6}', first):
            whole = int(float(units))
            if whole != float(units):
                raise ValueError(f'{row[4]}: {units} units is not a whole number')
            total += whole
            if not nstp_choices:
                subjects.append({
                    'code': row[1] + row[2], 'title': row[4], 'units': whole, 'year': year,
                    'term': TERMS[term], 'summer': term == 'Summer', 'requires': row[9],
                    'plan': delivery(row[8], whole)})
        elif not first and units:
            if float(units) != total:
                raise ValueError(f'year {year} {term} term: units add up to {total}, the workbook says {units}')
        elif first and first != 'Course ID' and 'Course List' not in first:
            raise ValueError(f'unexpected row "{first}"')

    by_title = {s['title']: s for s in subjects}
    if len(by_title) != len(subjects) or len({s['code'] for s in subjects}) != len(subjects):
        raise ValueError('a subject is listed twice')

    edges, co_edges = [], []
    for s in subjects:
        before, _, together = s['requires'].partition(' / ')
        for names, target in ((before, edges), (together, co_edges)):
            for name in filter(None, (n.strip() for n in names.split(','))):
                if name not in by_title:
                    raise ValueError(f'{s["code"]} requires "{name}", which is not in this program')
                other = by_title[name]
                if (other['year'], other['term']) > (s['year'], s['term']):
                    raise ValueError(f'{s["code"]} requires {other["code"]}, which comes later')
                target.append((s['code'], other['code']))
    edges += [(a, b) for a, b in co_edges if (b, a) not in edges]
    return program, subjects, edges


def sql(value):
    return 'NULL' if value is None else str(value) if isinstance(value, int) else "N'" + value.replace("'", "''") + "'"


def main():
    paths = sys.argv[1:] or sorted(glob.glob(os.path.join(ASSETS, 'Program_Curriculum*.xlsx')))
    if not paths:
        sys.exit('No Program_Curriculum workbooks found.')

    programs, subject_rows, edge_rows = [], [], []
    for path in paths:
        name = os.path.basename(path)
        try:
            program, subjects, edges = read(path)
        except ValueError as error:
            sys.exit(f'{name}: {error}')
        if program in programs:
            sys.exit(f'{name}: {program} is already covered by another workbook.')
        programs.append(program)
        subject_rows.append(f'-- {program}: {name}')
        for s in subjects:
            kind, lec, lab, room, ojt = s['plan']
            cells = [program, s['code'], s['title'], s['units'], s['year'], s['term'], kind, lec, lab, room, ojt]
            note = '   -- summer term in the workbook' if s['summer'] else ''
            subject_rows.append(('(' + ', '.join(map(sql, cells)) + ')', note))
        edge_rows += ['(' + ', '.join(map(sql, (program, a, b))) + ')' for a, b in edges]
        print(f'{program}: {len(subjects)} subjects, {sum(s["units"] for s in subjects)} units, '
              f'{len(edges)} pre/co-requisites  ({name})')

    last = max(i for i, r in enumerate(subject_rows) if isinstance(r, tuple))
    subject_sql = '\n'.join(
        r if isinstance(r, str) else f'    {r[0]}{";" if i == last else ","}{r[1]}'
        for i, r in enumerate(subject_rows))

    with open(os.path.join(HERE, 'seed-curriculum.template.sql'), encoding='utf-8') as f:
        text = f.read()
    for token, value in {
        '{{PROGRAMS}}': ',\n'.join(f'    ({sql(p)}, {sql(PROGRAM_NAMES[p])})' for p in programs),
        '{{SUBJECTS}}': subject_sql,
        '{{REQUISITES}}': ',\n'.join('    ' + r for r in edge_rows),
    }.items():
        text = text.replace(token, value)
    out = os.path.join(HERE, 'seed-curriculum.sql')
    # The BOM makes SSMS and sqlcmd read the file as UTF-8 whatever the PC's code page is.
    with open(out, 'w', encoding='utf-8-sig', newline='\r\n') as f:
        f.write(text)
    print('Wrote', os.path.normpath(out))


if __name__ == '__main__':
    main()
