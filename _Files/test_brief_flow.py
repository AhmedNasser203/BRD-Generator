#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Quick Brief-to-Document + DB Save Test
Tests the core flow: brief → AI → parse → save to DB
"""
import sys, io, json, requests, pyodbc, uuid, time
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')
sys.stderr = io.TextIOWrapper(sys.stderr.buffer, encoding='utf-8', errors='replace')

CONN_STR = (
    "Driver={ODBC Driver 17 for SQL Server};"
    "Server=.;Database=DynamicDocumentsAssistant10;"
    "Trusted_Connection=yes;TrustServerCertificate=yes;"
)
N8N_BRIEF = "http://localhost:5678/webhook/brief-to-document"
TEMPLATE_ID = 9
USER_ID = "A79C879C-2AEB-4C80-B1CF-E5DF60442955"
SESSION_ID = "BRS_TEST_" + uuid.uuid4().hex[:6].upper()

BRIEF = """خدمة تسجيل تطبيقات التوصيل - هيئة الاتصالات وتقنية المعلومات

تهدف الخدمة إلى تمكين مقدمي خدمات التوصيل من تسجيل تطبيقاتهم إلكترونياً.

الإجراءات الرئيسية:
1. تقديم طلب التسجيل: يدخل مقدم الطلب عبر النفاذ الوطني ويعبئ استبيان التأهيل
2. دراسة الطلب: يحيل مدير الإدارة الطلب للدارس المختص
3. إصدار شهادة التسجيل: يعتمد المدير التقني القرار

الأدوار: مقدم الطلب، مدير الإدارة، الدارس، المدير التقني، الموظف التقني
التكامل: النفاذ الوطني، السجل التجاري، بوابة الإشعارات
SLA: تعيين دارس خلال يوم عمل، مدة الدراسة 5 أيام، الشهادة صالحة سنة"""

print("=" * 70)
print("  BRIEF-TO-DOCUMENT FLOW TEST")
print(f"  Session: {SESSION_ID}")
print("=" * 70)
print()

# ── 1. Get template structure ──────────────────────────────────────
conn = pyodbc.connect(CONN_STR, timeout=5)
cursor = conn.cursor()

cursor.execute("""
    SELECT s.Id, s.Code, f.Id, f.FieldCode, f.FieldType, f.FieldOptions
    FROM Sections s
    JOIN Fields f ON f.SectionId = s.Id
    WHERE s.TemplateId = ?
    ORDER BY s.SortOrder, f.SortOrder
""", TEMPLATE_ID)
rows = cursor.fetchall()

from collections import defaultdict, OrderedDict
sections = defaultdict(list)
section_meta = OrderedDict()
for r in rows:
    section_meta[r[0]] = r[1]
    field = {
        "fieldId": r[2], "code": r[3], "name": r[3],
        "type": "Text", "fieldType": r[4], "isRequired": True,
        "columns": [], "dynamicFields": [],
        "helpText": None, "prompt": None, "includeDynamicFields": False
    }
    if r[5]:
        try:
            opts = json.loads(r[5])
            if "columns" in opts:
                field["columns"] = opts["columns"]
        except: pass
    sections[r[0]].append(field)

template_payload = {
    "sections": [
        {"sectionId": sid, "code": scode, "name": scode, "fields": sections[sid]}
        for sid, scode in section_meta.items()
    ]
}
print(f"Template: {len(section_meta)} sections, {len(rows)} fields")
for sid, scode in section_meta.items():
    print(f"  {scode}: {len(sections[sid])} fields")
print()

# ── 2. Call n8n brief endpoint ─────────────────────────────────────
instructions = """أرجع JSON فقط بهذا الهيكل:
{
  "sections": {
    "BASIC_INFO": {"PROJECT_TITLE": "...", "CHANGE_LOG": [...], "REVIEW_LIST": [...], "APPROVAL_LIST": [...]},
    "GENERAL_INTRO": {"BUSINESS_NEED": "...", "DOCUMENT_SCOPE": "...", "OBJECTIVES": [...], "REFERENCES": "...", "ASSUMPTIONS": [...], "OUT_OF_SCOPE": [...], "TERMS_DEFINITIONS": [...]},
    "USER_ROLES": {"USER_ROLES_TABLE": [...]},
    "BUSINESS_PROCESSES": {"BUSINESS_PROCESSES_LIST": "..."},
    "MESSAGES": {"MESSAGE_NOTES": "...", "MESSAGES_TABLE": [...]}
  }
}
كل قيمة نصية يجب أن تكون باللغة العربية. للحقول ذات المصفوفات اجعلها مصفوفات JSON."""

print("Calling n8n brief endpoint (may take ~90s)...")
sys.stdout.flush()
t0 = time.time()

try:
    resp = requests.post(
        N8N_BRIEF,
        json={
            "action": "generate_from_brief",
            "brief": BRIEF,
            "templateStructure": template_payload,
            "instructions": instructions,
            "modelHint": "heavy"
        },
        timeout=240
    )
    elapsed = time.time() - t0
    print(f"  HTTP {resp.status_code} | {len(resp.text)} bytes | {elapsed:.0f}s")
    sys.stdout.flush()

    result = resp.json()
    success = result.get("success", True)
    output = result.get("output", "")
    error = result.get("error", "")

    if not success:
        print(f"  AI ERROR: {error}")
        sys.exit(1)

    print(f"  Output length: {len(output)} chars")
    print()

except Exception as e:
    print(f"  FAILED: {e}")
    sys.exit(1)

# ── 3. Parse AI response ───────────────────────────────────────────
print("Parsing AI response...")
fields_extracted = {}
try:
    cleaned = output.strip()
    if cleaned.startswith("```json"): cleaned = cleaned[7:]
    elif cleaned.startswith("```"): cleaned = cleaned[3:]
    if cleaned.endswith("```"): cleaned = cleaned[:-3]
    cleaned = cleaned.strip()

    # Find JSON start
    b_idx = cleaned.find("{")
    a_idx = cleaned.find("[")
    if b_idx >= 0 and (a_idx < 0 or b_idx <= a_idx):
        start = b_idx
    elif a_idx >= 0:
        start = a_idx
    else:
        start = 0
    if start > 0:
        cleaned = cleaned[start:]

    parsed = json.loads(cleaned)
    secs = parsed.get("sections", parsed)

    if isinstance(secs, dict):
        print(f"  Format: Object | Sections: {list(secs.keys())}")
        for sk, sv in secs.items():
            if isinstance(sv, dict):
                for fk, fv in sv.items():
                    if isinstance(fv, (list, dict)):
                        fields_extracted[fk] = json.dumps(fv, ensure_ascii=False)
                    elif fv:
                        fields_extracted[fk] = str(fv)
    elif isinstance(secs, list):
        print(f"  Format: Array | Items: {len(secs)}")
        for item in secs:
            code = item.get("code", "")
            for fk, fv in item.items():
                if fk in ("code", "sectionId", "name"): continue
                if isinstance(fv, (list, dict)):
                    fields_extracted[fk] = json.dumps(fv, ensure_ascii=False)
                elif fv:
                    fields_extracted[fk] = str(fv)

    print(f"  Fields extracted: {len(fields_extracted)}/15")
    for fk, fv in fields_extracted.items():
        print(f"    {fk:<28} {len(fv):>6} chars | {fv[:60].replace(chr(10),' ')}...")

except Exception as e:
    print(f"  PARSE ERROR: {e}")
    print(f"  Output preview: {output[:300]}")
    sys.exit(1)

print()

# ── 4. Save to DB ──────────────────────────────────────────────────
print("Saving to database...")
try:
    doc_id = str(uuid.uuid4()).upper()
    section_ids = list(section_meta.keys())

    cursor.execute("""
        INSERT INTO Sessions (SessionId, UserId, TemplateId, ProjectName, Status,
                              SelectedSections, TotalSteps, CompletedSteps,
                              CreatedAt, LastUpdated, CurrentVersion)
        VALUES (?, ?, ?, N'BRS - تسجيل تطبيقات التوصيل (Test)', 1,
                ?, 15, 0, GETUTCDATE(), GETUTCDATE(), 1)
    """, SESSION_ID, USER_ID, TEMPLATE_ID, json.dumps(section_ids))

    cursor.execute("""
        INSERT INTO GeneratedDocuments (Id, SessionId, UserId, TemplateId, Title,
                                        Content, Format, FileSize, Status,
                                        GeneratedAt, IsActive, Version, DownloadCount)
        VALUES (?, ?, ?, ?, N'BRS - تسجيل تطبيقات التوصيل (Test)',
                '', 'markdown', 0, 1, GETUTCDATE(), 1, 1, 0)
    """, doc_id, SESSION_ID, USER_ID, TEMPLATE_ID)

    cursor.execute("""
        INSERT INTO GeneratedSections (GeneratedDocumentsId, SectionId, GeneratedContent, GeneratedAt)
        SELECT ?, s.Id, '', GETUTCDATE() FROM Sections s WHERE s.TemplateId = ?
        ORDER BY s.SortOrder
    """, doc_id, TEMPLATE_ID)

    conn.commit()
    print(f"  Session: {SESSION_ID}")
    print(f"  Document: {doc_id}")

    # Save generated fields
    saved = 0
    for sec_id, sec_code in section_meta.items():
        cursor.execute(
            "SELECT Id FROM GeneratedSections WHERE GeneratedDocumentsId=? AND SectionId=?",
            doc_id, sec_id
        )
        gs = cursor.fetchone()
        if not gs:
            print(f"  WARNING: No GeneratedSection for {sec_code}")
            continue
        gs_id = gs[0]

        for field in sections[sec_id]:
            fcode = field["code"]
            if fcode not in fields_extracted:
                continue
            value = fields_extracted[fcode]
            cursor.execute("""
                INSERT INTO GeneratedFields
                    (FieldId, FieldValue, AiProcessingStatus, SectionId,
                     GeneratedDocumentsId, GeneratedSectionId, GeneratedAt)
                VALUES (?, ?, 0, ?, ?, ?, GETUTCDATE())
            """, field["fieldId"], value, sec_id, doc_id, gs_id)
            saved += 1

    conn.commit()
    print(f"  Fields saved: {saved}/15")

except Exception as e:
    conn.rollback()
    print(f"  DB ERROR: {e}")
    sys.exit(1)

conn.close()

print()
print("=" * 70)
print(f"  RESULT: {'PASS' if len(fields_extracted) >= 10 and saved >= 10 else 'PARTIAL'}")
print(f"  Fields from AI: {len(fields_extracted)}/15")
print(f"  Fields saved to DB: {saved}/15")
print("=" * 70)
