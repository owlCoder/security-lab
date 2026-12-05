-- ASN-04 / ASN-06 demo data (Stela, member 1).
-- Run only after the API has applied the assignments schema migration.
INSERT INTO assignments.assignments
    (id, course_id, group_id, scope, published_lab_revision_id, available_from_utc, due_at_utc,
     max_attempts, allow_start_after_deadline, status)
VALUES
    ('a5500000-0000-4000-8000-000000000015',
     'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
     NULL,
     1,
     'revision-demo-1',
     NULL,
     now() + interval '14 days',
     2,
     false,
     1)
ON CONFLICT (id) DO NOTHING;
