-- Migration: 006-make-header-fields-optional
-- Date: 2026-04-06
-- Description: Make revision list, review list, and approval list optional.
--              These are informational cover-page fields that BAs should fill only when ready.

-- Field 22: قائمة التعديلات (Revision List) — optional
UPDATE Fields SET IsRequired = 0 WHERE Id = 22;

-- Field 23: قائمة المراجعة (Review List) — optional
UPDATE Fields SET IsRequired = 0 WHERE Id = 23;

-- Field 24: قائمة الاعتماد (Approval List) — optional
UPDATE Fields SET IsRequired = 0 WHERE Id = 24;

-- Also make the section-level IsRequired = 0 for these sections if they are marked required
-- (Safe no-op if they are already optional)
UPDATE Sections SET IsRequired = 0
WHERE Id IN (
    SELECT DISTINCT s.Id
    FROM Sections s
    INNER JOIN Fields f ON f.SectionId = s.Id
    WHERE f.Id IN (22, 23, 24)
);

PRINT 'Fields 22, 23, 24 are now optional.';
