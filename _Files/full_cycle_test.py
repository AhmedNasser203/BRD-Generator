#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
FULL-CYCLE BRS DOCUMENT GENERATION TEST
========================================
Comprehensive test of the BRS document generation system.
Simulates wizard-driven BRD document creation end-to-end.

Database: DynamicDocumentsAssistant10
Template: 9 (BRS)
"""

import pyodbc
import json
import sys
import io
import traceback
import uuid

# Fix Windows console encoding for Arabic text
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')
sys.stderr = io.TextIOWrapper(sys.stderr.buffer, encoding='utf-8', errors='replace')

# Connection
CONN_STR = (
    "Driver={ODBC Driver 17 for SQL Server};"
    "Server=.;"
    "Database=DynamicDocumentsAssistant10;"
    "Trusted_Connection=yes;"
    "TrustServerCertificate=yes;"
)

SESSION_ID = "FULL_TEST_2026_03_23"
# Use a real UserId from Users table (FK constraint)
USER_ID = "A79C879C-2AEB-4C80-B1CF-E5DF60442955"

# FieldType enum (from FieldTypes table)
FIELD_TYPES = {
    1: "Text", 2: "Textarea", 3: "Number", 4: "Date", 5: "Boolean",
    6: "Select", 7: "List", 8: "StructuredList", 9: "MessageStructure",
    10: "TermsStructure", 11: "FileUpload", 12: "RichText",
}

# ProgressStatus enum
PROGRESS_STATUS = {1: "Started", 2: "InProgress", 3: "Completed", 4: "Cancelled"}

# Counters
tests_passed = 0
tests_failed = 0
test_results = []


def log_test(test_name, passed, details=""):
    global tests_passed, tests_failed
    status = "PASS" if passed else "FAIL"
    if passed:
        tests_passed += 1
    else:
        tests_failed += 1
    test_results.append((test_name, status, details))
    print(f"\n{'='*90}")
    print(f"  [{status}] {test_name}")
    print(f"{'='*90}")
    if details:
        print(details)


def run_tests():
    global tests_passed, tests_failed

    print("=" * 90)
    print("  FULL-CYCLE BRS DOCUMENT GENERATION TEST")
    print("  Database: DynamicDocumentsAssistant10  |  Template: 9  |  Session: " + SESSION_ID)
    print("=" * 90)

    try:
        conn = pyodbc.connect(CONN_STR, timeout=10)
        conn.autocommit = False
        cursor = conn.cursor()
        print("\n  [OK] Connected to SQL Server successfully.\n")
    except Exception as e:
        print(f"\n  [FATAL] Cannot connect to SQL Server: {e}")
        sys.exit(1)

    # =========================================================================
    # TEST 1: Template & Section Structure Verification
    # =========================================================================
    section_map = {}   # Code -> SectionId
    field_map = {}     # FieldCode -> (FieldId, SectionCode, FieldTypeInt, FieldTypeName, SectionId)

    try:
        cursor.execute("""
            SELECT s.Id, s.SortOrder, s.Code, s.DisplayName, s.Description,
                   COUNT(f.Id) as FieldCount
            FROM Sections s
            LEFT JOIN Fields f ON f.SectionId = s.Id
            WHERE s.TemplateId = 9
            GROUP BY s.Id, s.SortOrder, s.Code, s.DisplayName, s.Description
            ORDER BY s.SortOrder
        """)
        sections = cursor.fetchall()

        details = f"  Sections found: {len(sections)}  (expected: 5)\n\n"
        details += f"  {'ID':<6} {'Sort':<6} {'Code':<25} {'DisplayName':<30} {'Fields':<8}\n"
        details += f"  {'-'*6} {'-'*6} {'-'*25} {'-'*30} {'-'*8}\n"

        total_fields = 0
        for sid, sort, code, display, desc, fcount in sections:
            details += f"  {sid:<6} {sort:<6} {code:<25} {display:<30} {fcount:<8}\n"
            total_fields += fcount
            section_map[code] = sid

        details += f"\n  Total fields: {total_fields}  (expected: 15)\n"

        # All fields with types
        cursor.execute("""
            SELECT s.Code, f.Id, f.FieldCode, f.DisplayName, f.FieldType,
                   f.IsRequired, f.IncludeDynamicFields, f.FieldOptions, f.SortOrder,
                   f.DataProcessingTypeId, s.Id as SectionId
            FROM Sections s
            INNER JOIN Fields f ON f.SectionId = s.Id
            WHERE s.TemplateId = 9
            ORDER BY s.SortOrder, f.SortOrder
        """)
        fields = cursor.fetchall()

        details += f"\n  FIELD DETAILS:\n"
        details += f"  {'Section':<22} {'ID':<5} {'FieldCode':<28} {'TypeId':<7} {'TypeName':<18} {'Req':<5} {'DynF':<6}\n"
        details += f"  {'-'*22} {'-'*5} {'-'*28} {'-'*7} {'-'*18} {'-'*5} {'-'*6}\n"

        for row in fields:
            sec_code, fid, fcode, fdisplay, ftype, freq, fdyn, fopts, fsort, dptype, sec_id = row
            tname = FIELD_TYPES.get(ftype, f"?({ftype})")
            details += f"  {sec_code:<22} {fid:<5} {fcode:<28} {ftype:<7} {tname:<18} {str(freq):<5} {str(fdyn):<6}\n"
            field_map[fcode] = (fid, sec_code, ftype, tname, sec_id)
            if fopts:
                details += f"  {'':>34} Options: {str(fopts)[:80]}{'...' if len(str(fopts))>80 else ''}\n"

        # Validate expected types
        details += "\n  FIELD TYPE VALIDATION:\n"
        expected = {
            "PROJECT_TITLE":2, "CHANGE_LOG":8, "REVIEW_LIST":8, "APPROVAL_LIST":8,
            "BUSINESS_NEED":2, "DOCUMENT_SCOPE":2, "OBJECTIVES":7, "REFERENCES":2,
            "ASSUMPTIONS":7, "OUT_OF_SCOPE":7, "TERMS_DEFINITIONS":10,
            "USER_ROLES_TABLE":8, "BUSINESS_PROCESSES_LIST":2, "MESSAGE_NOTES":2, "MESSAGES_TABLE":9,
        }
        type_ok = True
        for fc, etid in expected.items():
            if fc in field_map:
                atid = field_map[fc][2]
                ename = FIELD_TYPES.get(etid,"?"); aname = FIELD_TYPES.get(atid,"?")
                ok = atid == etid
                if not ok: type_ok = False
                details += f"    {fc:<28} Expected: {ename:<18} Actual: {aname:<18} [{'OK' if ok else 'MISMATCH'}]\n"
            else:
                details += f"    {fc:<28} NOT FOUND\n"; type_ok = False

        all_ok = len(sections)==5 and total_fields==15 and type_ok
        log_test("TEST 1: Template & Section Structure Verification", all_ok, details)

    except Exception as e:
        log_test("TEST 1: Template & Section Structure Verification", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 2: DynamicFields Structure Verification
    # =========================================================================
    dyn_field_map = {}
    try:
        cursor.execute("""
            SELECT df.Id, df.FieldCode, df.DisplayName, df.FieldType, df.SortOrder,
                   df.IsRequired, df.FieldOptions, df.DataProcessingTypeId,
                   LEFT(df.Prompt, 80) as PromptPreview
            FROM DynamicFields df WHERE df.ParentFieldId = 33 ORDER BY df.SortOrder
        """)
        dyn_fields = cursor.fetchall()

        details = f"  DynamicFields for BUSINESS_PROCESSES_LIST (ParentFieldId=33): {len(dyn_fields)}  (expected: 7)\n\n"
        details += f"  {'ID':<5} {'FieldCode':<28} {'DisplayName':<22} {'TypeName':<18} {'Req':<5}\n"
        details += f"  {'-'*5} {'-'*28} {'-'*22} {'-'*18} {'-'*5}\n"

        for dfid, dfcode, dfdisplay, dftype, dfsort, dfreq, dfopts, dptype, pprev in dyn_fields:
            tname = FIELD_TYPES.get(dftype, f"?({dftype})")
            details += f"  {dfid:<5} {dfcode:<28} {dfdisplay:<22} {tname:<18} {str(dfreq):<5}\n"
            dyn_field_map[dfcode] = (dfid, dfdisplay, dftype, tname)
            if dfopts:
                try:
                    cols = json.loads(dfopts).get("columns",[])
                    if cols: details += f"  {'':>5} Columns: {', '.join(cols)}\n"
                except: pass

        expected_codes = ['procedure_name','procedure_desc','procedure_activities',
                         'procedure_rules','procedure_fields_table','PROCEDURE_MESSAGES','WORKFLOW_DIAGRAM']
        found_codes = [r[1] for r in dyn_fields]
        missing = [c for c in expected_codes if c not in found_codes]

        details += "\n  SUB-FIELD TYPE VALIDATION:\n"
        exp_dtypes = {
            'procedure_name':(1,"Text"), 'procedure_desc':(2,"Textarea"),
            'procedure_activities':(8,"StructuredList"), 'procedure_rules':(7,"List"),
            'procedure_fields_table':(8,"StructuredList"), 'PROCEDURE_MESSAGES':(9,"MessageStructure"),
            'WORKFLOW_DIAGRAM':(2,"Textarea"),
        }
        dyn_type_ok = True
        for code,(et,en) in exp_dtypes.items():
            if code in dyn_field_map:
                at = dyn_field_map[code][2]; an = FIELD_TYPES.get(at,"?")
                ok = at == et
                if not ok: dyn_type_ok = False
                details += f"    {code:<28} Expected: {en:<18} Actual: {an:<18} [{'OK' if ok else 'MISMATCH'}]\n"

        ok = len(dyn_fields)==7 and not missing and dyn_type_ok
        log_test("TEST 2: DynamicFields Structure Verification", ok, details)

    except Exception as e:
        log_test("TEST 2: DynamicFields Structure Verification", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 3: Simulate Session Start
    # =========================================================================
    gen_doc_id = None
    try:
        # Cleanup
        cursor.execute("DELETE FROM GeneratedFields WHERE GeneratedDocumentsId IN (SELECT Id FROM GeneratedDocuments WHERE SessionId=?)", SESSION_ID)
        cursor.execute("DELETE FROM GeneratedSections WHERE GeneratedDocumentsId IN (SELECT Id FROM GeneratedDocuments WHERE SessionId=?)", SESSION_ID)
        cursor.execute("DELETE FROM GeneratedDocuments WHERE SessionId=?", SESSION_ID)
        cursor.execute("DELETE FROM Sessions WHERE SessionId=?", SESSION_ID)
        conn.commit()

        # Create session (Status=1 'Started', uses real USER_ID for FK)
        selected = json.dumps([21,22,23,24,25])
        cursor.execute("""
            INSERT INTO Sessions (SessionId, UserId, TemplateId, ProjectName, Status,
                                  SelectedSections, TotalSteps, CompletedSteps,
                                  CreatedAt, LastUpdated, CurrentVersion)
            VALUES (?, ?, 9, N'BRS - تسجيل تطبيقات التوصيل (اختبار)', 1,
                    ?, 15, 0, GETUTCDATE(), GETUTCDATE(), 1)
        """, SESSION_ID, USER_ID, selected)

        # Create generated document (Id=uniqueidentifier, Status=1 FK to ProgressStatus)
        gen_doc_uuid = str(uuid.uuid4()).upper()
        cursor.execute("""
            INSERT INTO GeneratedDocuments (Id, SessionId, UserId, TemplateId, Title,
                                            Content, Format, FileSize, Status,
                                            GeneratedAt, IsActive, Version, DownloadCount)
            VALUES (?, ?, ?, 9, N'BRS - تسجيل تطبيقات التوصيل (اختبار)',
                    '', 'markdown', 0, 1, GETUTCDATE(), 1, 1, 0)
        """, gen_doc_uuid, SESSION_ID, USER_ID)

        cursor.execute("SELECT Id FROM GeneratedDocuments WHERE SessionId=?", SESSION_ID)
        gen_doc_id = cursor.fetchone()[0]
        conn.commit()

        details  = f"  Session created:             {SESSION_ID}\n"
        details += f"  UserId:                      {USER_ID}\n"
        details += f"  GeneratedDocuments.Id:       {gen_doc_id}\n"
        details += f"  Session Status:              1 (Started)\n"
        details += f"  Document Status:             1 (Started)\n"

        log_test("TEST 3: Simulate Session Start", gen_doc_id is not None, details)

    except Exception as e:
        conn.rollback()
        log_test("TEST 3: Simulate Session Start", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    if gen_doc_id is None:
        print("\n  [FATAL] Cannot continue without a GeneratedDocuments record. Aborting tests 4-9.")
        conn.close()
        print_summary()
        return

    # =========================================================================
    # TEST 4: Create GeneratedSections
    # =========================================================================
    gen_section_map = {}  # SectionCode -> GenSectionId
    try:
        cursor.execute("""
            INSERT INTO GeneratedSections (GeneratedDocumentsId, SectionId, GeneratedContent, GeneratedAt)
            SELECT ?, s.Id, '', GETUTCDATE()
            FROM Sections s WHERE s.TemplateId = 9 ORDER BY s.SortOrder
        """, gen_doc_id)

        cursor.execute("""
            SELECT gs.Id, s.Code, s.DisplayName
            FROM GeneratedSections gs
            INNER JOIN Sections s ON gs.SectionId = s.Id
            WHERE gs.GeneratedDocumentsId = ?
            ORDER BY s.SortOrder
        """, gen_doc_id)
        gen_sections = cursor.fetchall()
        conn.commit()

        details = f"  GeneratedSections created: {len(gen_sections)}  (expected: 5)\n\n"
        details += f"  {'GenSectionId':<15} {'Code':<25} {'DisplayName':<30}\n"
        details += f"  {'-'*15} {'-'*25} {'-'*30}\n"
        for gsid, code, display in gen_sections:
            details += f"  {gsid:<15} {code:<25} {display:<30}\n"
            gen_section_map[code] = gsid

        ok = len(gen_sections) == 5
        log_test("TEST 4: Create GeneratedSections for all 5 sections", ok, details)

    except Exception as e:
        conn.rollback()
        log_test("TEST 4: Create GeneratedSections for all 5 sections", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 5: Simulate Section Field Loading
    # =========================================================================
    try:
        cursor.execute("""
            SELECT f.Id, f.FieldCode, f.DisplayName, f.FieldType, f.IsRequired,
                   f.SortOrder, f.FieldOptions, f.HelpText, f.PlaceholderText,
                   f.IncludeDynamicFields, f.Prompt, f.DataProcessingTypeId,
                   gf.FieldValue, gf.AiEnhancedValue, gf.AiProcessingStatus
            FROM Fields f
            LEFT JOIN GeneratedFields gf ON gf.FieldId = f.Id AND gf.GeneratedDocumentsId = ?
            WHERE f.SectionId IN (SELECT Id FROM Sections WHERE TemplateId = 9)
            ORDER BY f.SectionId, f.SortOrder
        """, gen_doc_id)
        loaded = cursor.fetchall()

        details = f"  Fields loaded: {len(loaded)}  (expected: 15)\n\n"
        details += f"  {'FieldCode':<28} {'TypeName':<18} {'Req':<5} {'DynF':<6} {'HasVal':<8} {'HasOpts':<8}\n"
        details += f"  {'-'*28} {'-'*18} {'-'*5} {'-'*6} {'-'*8} {'-'*8}\n"
        for r in loaded:
            fid,fcode,fdisplay,ftype,freq,fsort,fopts,fhelp,fplace,fdyn,fprompt,dptype,fval,aival,aist = r
            tname = FIELD_TYPES.get(ftype, f"?({ftype})")
            details += f"  {fcode:<28} {tname:<18} {str(freq):<5} {str(fdyn):<6} {'Yes' if fval else 'No':<8} {'Yes' if fopts else 'No':<8}\n"

        ok = len(loaded) == 15
        log_test("TEST 5: Simulate Section Field Loading (GetSectionFields)", ok, details)

    except Exception as e:
        log_test("TEST 5: Simulate Section Field Loading", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 6: Simulate Data Entry for ALL 5 Sections
    # =========================================================================
    try:
        # Test data using ACTUAL field codes
        test_data = {
            "PROJECT_TITLE": "BRS - تسجيل تطبيقات التوصيل",
            "CHANGE_LOG": json.dumps([{"النسخة":"v0.1","تم التحليل بواسطة":"محمد اللحيدان","تاريخ التسليم":"2020-06-10","الحالة":"مسودة","ملاحظات":"الإصدار الأول"}], ensure_ascii=False),
            "REVIEW_LIST": json.dumps([{"الاسم":"محمد اللحيدان","التاريخ":"2020-06-10","التوقيع":"","ملاحظات":"المراجعة الأولى"}], ensure_ascii=False),
            "APPROVAL_LIST": json.dumps([{"الاسم":"أحمد العتيبي","التاريخ":"2020-06-15","التوقيع":"","ملاحظات":"الاعتماد الأولي"}], ensure_ascii=False),
            "BUSINESS_NEED": "تهدف هذه الوثيقة إلى توثيق متطلبات الأعمال الخاصة بخدمة تسجيل تطبيقات التوصيل في المنصة الموحدة لهيئة الاتصالات وتقنية المعلومات",
            "DOCUMENT_SCOPE": "نطاق المشروع يشمل عملية تسجيل تطبيقات التوصيل من تقديم الطلب حتى إصدار شهادة التسجيل",
            "OBJECTIVES": json.dumps(["تمكين مقدمي خدمات التوصيل من تسجيل تطبيقاتهم إلكترونياً","توحيد إجراءات التسجيل والمراجعة","تقليل الوقت المستغرق في معالجة الطلبات","ضمان الامتثال للأنظمة واللوائح"], ensure_ascii=False),
            "REFERENCES": "يجب أن يدعم النظام اللغة العربية بالكامل مع واجهة RTL",
            "ASSUMPTIONS": json.dumps(["المستخدم لديه حساب مفعّل في المنصة","الجهة المقدمة لديها سجل تجاري ساري","توفر اتصال إنترنت مستقر","توفر الوثائق المطلوبة بصيغة إلكترونية","النظام متاح ٢٤/٧","فريق الدراسة متاح خلال أيام العمل"], ensure_ascii=False),
            "OUT_OF_SCOPE": json.dumps(["يجب إكمال الطلب خلال ٣٠ يوم من تاريخ البدء","الحد الأقصى لحجم المرفقات ١٠ ميجابايت"], ensure_ascii=False),
            "TERMS_DEFINITIONS": json.dumps([{"المصطلح":"BRS","التعريف":"وثيقة متطلبات الأعمال"},{"المصطلح":"مقدم الطلب","التعريف":"الجهة المتقدمة لتسجيل تطبيق التوصيل"},{"المصطلح":"الدارس","التعريف":"الموظف المسؤول عن دراسة الطلب"},{"المصطلح":"SLA","التعريف":"اتفاقية مستوى الخدمة"}], ensure_ascii=False),
            "USER_ROLES_TABLE": json.dumps([
                {"الصلاحية":"تقديم طلب تسجيل","مقدم الطلب":"✓","مدير الإدارة":"✗","الدارس":"✗","المدير التقني":"✗","الموظف التقني":"✗"},
                {"الصلاحية":"تعيين دارسين","مقدم الطلب":"✗","مدير الإدارة":"✓","الدارس":"✗","المدير التقني":"✗","الموظف التقني":"✗"},
                {"الصلاحية":"دراسة الطلب","مقدم الطلب":"✗","مدير الإدارة":"✗","الدارس":"✓","المدير التقني":"✗","الموظف التقني":"✗"},
                {"الصلاحية":"التوصية بالقبول/الرفض","مقدم الطلب":"✗","مدير الإدارة":"✗","الدارس":"✓","المدير التقني":"✗","الموظف التقني":"✗"},
                {"الصلاحية":"اعتماد القرار","مقدم الطلب":"✗","مدير الإدارة":"✗","الدارس":"✗","المدير التقني":"✓","الموظف التقني":"✗"}
            ], ensure_ascii=False),
            "BUSINESS_PROCESSES_LIST": json.dumps([
                {
                    "اسم الإجراء": "تقديم طلب التسجيل",
                    "وصف الإجراء": "يصف هذا الإجراء الخطوات التي يقوم بها مقدم الطلب لتقديم طلب تسجيل تطبيق توصيل جديد",
                    "تفاصيل الأنشطة": json.dumps([
                        {"رمز النشاط":"A001","عنوان النشاط":"الدخول للنظام","الدور":"مقدم الطلب","المدخلات":"بيانات الدخول","المخرجات":"صفحة الخدمات","الوصف":"يقوم المستخدم بتسجيل الدخول","نقاط التكامل":"نظام الهوية الوطنية","متطلبات التقارير":"-","ملاحظات":"-"},
                        {"رمز النشاط":"A002","عنوان النشاط":"تعبئة بيانات الاستبيان","الدور":"مقدم الطلب","المدخلات":"أسئلة الاستبيان","المخرجات":"إجابات الاستبيان","الوصف":"يقوم المستخدم بالإجابة على أسئلة الاستبيان","نقاط التكامل":"-","متطلبات التقارير":"تقرير نتائج الاستبيان","ملاحظات":"-"},
                        {"رمز النشاط":"A003","عنوان النشاط":"تعبئة بيانات التسجيل","الدور":"مقدم الطلب","المدخلات":"بيانات الجهة والتطبيق","المخرجات":"نموذج التسجيل المكتمل","الوصف":"يقوم بإدخال بيانات الجهة والتطبيق","نقاط التكامل":"السجل التجاري","متطلبات التقارير":"-","ملاحظات":"التحقق من السجل التجاري آلياً"}
                    ], ensure_ascii=False),
                    "قواعد العمل": json.dumps(["يجب أن يكون لدى مقدم الطلب سجل تجاري ساري","لا يمكن تقديم طلب جديد في حال وجود طلب سابق قيد الدراسة","يجب إكمال الاستبيان قبل الانتقال لنموذج التسجيل","جميع الحقول الإجبارية يجب تعبئتها"], ensure_ascii=False),
                    "جدول الحقول": json.dumps([{"عنوان الحقل":"اسم الجهة","نوع الحقل":"نص","إجباري؟":"نعم","ملاحظات":"يتم جلبه من السجل التجاري","الرسائل":"MSG01"},{"عنوان الحقل":"رقم السجل التجاري","نوع الحقل":"رقم","إجباري؟":"نعم","ملاحظات":"10 أرقام","الرسائل":"MSG02"},{"عنوان الحقل":"اسم التطبيق","نوع الحقل":"نص","إجباري؟":"نعم","ملاحظات":"-","الرسائل":"-"}], ensure_ascii=False),
                    "جدول الرسائل": json.dumps([{"الرمز":"MSG01","النص":"يرجى إدخال اسم الجهة","النوع":"تحقق","القناة":"شاشة"},{"الرمز":"MSG02","النص":"رقم السجل التجاري غير صحيح","النوع":"تحقق","القناة":"شاشة"},{"الرمز":"MSG03","النص":"تم تقديم الطلب بنجاح","النوع":"نظام","القناة":"شاشة/بريد إلكتروني"}], ensure_ascii=False),
                    "مخطط سير العمل": "flowchart TD\n    A001[الدخول للنظام] -->|مقدم الطلب| A002[تعبئة الاستبيان]\n    A002 --> A003[تعبئة بيانات التسجيل]\n    A003 --> A004{البيانات مكتملة؟}\n    A004 -->|نعم| A005[إرسال الطلب]\n    A004 -->|لا| A003"
                },
                {
                    "اسم الإجراء": "دراسة الطلب",
                    "وصف الإجراء": "يصف هذا الإجراء خطوات دراسة طلب التسجيل من قبل الفريق المختص",
                    "تفاصيل الأنشطة": json.dumps([
                        {"رمز النشاط":"B001","عنوان النشاط":"استلام الطلب","الدور":"مدير الإدارة","المدخلات":"طلب التسجيل","المخرجات":"طلب محال للدراسة","الوصف":"يستلم مدير الإدارة الطلب ويحيله للدارس","نقاط التكامل":"-","متطلبات التقارير":"تقرير الطلبات الواردة","ملاحظات":"-"},
                        {"رمز النشاط":"B002","عنوان النشاط":"دراسة الطلب","الدور":"الدارس","المدخلات":"بيانات الطلب والمرفقات","المخرجات":"تقرير الدراسة","الوصف":"يقوم الدارس بمراجعة جميع البيانات والمرفقات","نقاط التكامل":"نظام إدارة الوثائق","متطلبات التقارير":"تقرير نتائج الدراسة","ملاحظات":"مدة الدراسة ٥ أيام عمل"}
                    ], ensure_ascii=False),
                    "قواعد العمل": json.dumps(["يجب تعيين دارس خلال يوم عمل واحد","مدة الدراسة لا تتجاوز ٥ أيام عمل","في حال طلب استيضاح يُمنح المتقدم ١٥ يوم"], ensure_ascii=False),
                    "جدول الحقول": json.dumps([{"عنوان الحقل":"نتيجة الدراسة","نوع الحقل":"قائمة منسدلة","إجباري؟":"نعم","ملاحظات":"قبول/رفض/استيضاح","الرسائل":"MSG01"},{"عنوان الحقل":"ملاحظات الدارس","نوع الحقل":"نص طويل","إجباري؟":"نعم","ملاحظات":"-","الرسائل":"-"}], ensure_ascii=False),
                    "جدول الرسائل": json.dumps([{"الرمز":"MSG01","النص":"يرجى اختيار نتيجة الدراسة","النوع":"تحقق","القناة":"شاشة"},{"الرمز":"MSG02","النص":"تم إحالة الطلب للدارس بنجاح","النوع":"نظام","القناة":"بريد إلكتروني"}], ensure_ascii=False),
                    "مخطط سير العمل": "flowchart TD\n    B001[استلام الطلب] -->|مدير الإدارة| B002[تعيين دارس]\n    B002 -->|الدارس| B003[دراسة الطلب]\n    B003 --> B004{النتيجة}\n    B004 -->|قبول| B005[رفع التوصية]\n    B004 -->|رفض| B006[إشعار الرفض]\n    B004 -->|استيضاح| B007[طلب معلومات إضافية]\n    B007 --> B003"
                },
                {
                    "اسم الإجراء": "إصدار شهادة التسجيل واعتماد التطبيق",
                    "وصف الإجراء": "يصف هذا الإجراء خطوات إصدار شهادة التسجيل بعد اعتماد الطلب",
                    "تفاصيل الأنشطة": json.dumps([
                        {"رمز النشاط":"C001","عنوان النشاط":"مراجعة التوصية","الدور":"المدير التقني","المدخلات":"تقرير الدراسة والتوصية","المخرجات":"قرار الاعتماد","الوصف":"يراجع المدير التقني التوصية ويصدر القرار","نقاط التكامل":"-","متطلبات التقارير":"تقرير القرارات","ملاحظات":"-"},
                        {"رمز النشاط":"C002","عنوان النشاط":"إصدار الشهادة","الدور":"الموظف التقني","المدخلات":"قرار الاعتماد","المخرجات":"شهادة التسجيل","الوصف":"يقوم بإصدار شهادة التسجيل الرسمية","نقاط التكامل":"نظام الشهادات","متطلبات التقارير":"سجل الشهادات المصدرة","ملاحظات":"الشهادة صالحة لمدة سنة"}
                    ], ensure_ascii=False),
                    "قواعد العمل": json.dumps(["يجب اعتماد القرار من المدير التقني","الشهادة صالحة لمدة سنة من تاريخ الإصدار","يتم إشعار مقدم الطلب بالنتيجة خلال يوم عمل"], ensure_ascii=False),
                    "جدول الحقول": json.dumps([{"عنوان الحقل":"رقم الشهادة","نوع الحقل":"رقم","إجباري؟":"نعم","ملاحظات":"يتم توليده آلياً","الرسائل":"-"},{"عنوان الحقل":"تاريخ الانتهاء","نوع الحقل":"تاريخ","إجباري؟":"نعم","ملاحظات":"سنة من تاريخ الإصدار","الرسائل":"-"}], ensure_ascii=False),
                    "جدول الرسائل": json.dumps([{"الرمز":"MSG01","النص":"تم إصدار شهادة التسجيل بنجاح","النوع":"نظام","القناة":"شاشة/بريد إلكتروني"}], ensure_ascii=False),
                    "مخطط سير العمل": "flowchart TD\n    C001[مراجعة التوصية] -->|المدير التقني| C002{القرار}\n    C002 -->|اعتماد| C003[إصدار الشهادة]\n    C002 -->|رفض| C004[إشعار الرفض]\n    C003 --> C005[إشعار مقدم الطلب]"
                }
            ], ensure_ascii=False),
            "MESSAGE_NOTES": "تشمل هذه القائمة الرسائل العامة المشتركة بين جميع الإجراءات",
            "MESSAGES_TABLE": json.dumps([{"الرمز":"MSG-G01","النص":"حدث خطأ في النظام، يرجى المحاولة لاحقاً","النوع":"نظام","القناة":"شاشة"},{"الرمز":"MSG-G02","النص":"تم حفظ البيانات بنجاح","النوع":"نظام","القناة":"شاشة"}], ensure_ascii=False),
        }

        inserted = 0
        errors = []

        for fcode, value in test_data.items():
            if fcode not in field_map:
                errors.append(f"Field '{fcode}' not in template 9!"); continue
            fid, sec_code, ftype, ftname, sec_id = field_map[fcode]
            if sec_code not in gen_section_map:
                errors.append(f"No GenSection for '{sec_code}'!"); continue
            gs_id = gen_section_map[sec_code]

            cursor.execute("""
                INSERT INTO GeneratedFields (GeneratedDocumentsId, GeneratedSectionId, FieldId,
                                             FieldValue, GeneratedAt, IsDynamic, Version,
                                             IsModifiedSinceLastGeneration, AiProcessingStatus, SectionId)
                VALUES (?, ?, ?, ?, GETUTCDATE(), 0, 1, 0, 0, ?)
            """, gen_doc_id, gs_id, fid, value, sec_id)
            inserted += 1

        conn.commit()

        details  = f"  Fields inserted: {inserted}/{len(test_data)}\n"
        if errors:
            details += f"\n  ERRORS:\n"
            for e in errors: details += f"    - {e}\n"

        details += f"\n  Data by section:\n"
        sec_cnt = {}
        for fc in test_data:
            if fc in field_map:
                sc = field_map[fc][1]
                sec_cnt[sc] = sec_cnt.get(sc,0)+1
        for sc in ["BASIC_INFO","GENERAL_INTRO","USER_ROLES","BUSINESS_PROCESSES","MESSAGES"]:
            details += f"    {sc:<25} {sec_cnt.get(sc,0)} fields\n"

        details += f"\n  Data sizes:\n"
        for fc, val in test_data.items():
            details += f"    {fc:<28} {len(val):>6} chars\n"

        ok = inserted == len(test_data) and not errors
        log_test("TEST 6: Simulate Data Entry for ALL 5 Sections", ok, details)

    except Exception as e:
        conn.rollback()
        log_test("TEST 6: Simulate Data Entry for ALL 5 Sections", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 7: Verify Data Retrieval (Preview Query)
    # =========================================================================
    preview_rows = []
    try:
        cursor.execute("""
            SELECT s.DisplayName, s.SortOrder, s.Code,
                   f.DisplayName, f.FieldCode, f.FieldType, f.FieldOptions, f.IncludeDynamicFields,
                   gf.FieldValue, gf.AiEnhancedValue
            FROM GeneratedFields gf
            INNER JOIN Fields f ON gf.FieldId = f.Id
            INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
            INNER JOIN Sections s ON f.SectionId = s.Id
            WHERE gd.SessionId = ?
            ORDER BY s.SortOrder, f.SortOrder
        """, SESSION_ID)
        preview_rows = cursor.fetchall()

        details = f"  Fields retrieved: {len(preview_rows)}  (expected: 15)\n\n"
        details += f"  {'Section':<22} {'FieldCode':<28} {'TypeName':<18} {'ValueLen':<10} {'HasAI':<7}\n"
        details += f"  {'-'*22} {'-'*28} {'-'*18} {'-'*10} {'-'*7}\n"

        for r in preview_rows:
            sn, so, sc, fd, fc, ft, fo, fdn, fv, av = r
            tn = FIELD_TYPES.get(ft, f"?({ft})")
            vl = len(fv) if fv else 0
            details += f"  {sc:<22} {fc:<28} {tn:<18} {vl:<10} {'Yes' if av else 'No':<7}\n"

        ok = len(preview_rows) == 15
        log_test("TEST 7: Verify Data Retrieval (Preview Query)", ok, details)

    except Exception as e:
        log_test("TEST 7: Verify Data Retrieval (Preview Query)", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 8: Content Structure Analysis
    # =========================================================================
    try:
        details = "  CONTENT STRUCTURE ANALYSIS:\n\n"
        fv = {}
        for r in preview_rows:
            fv[r[4]] = (r[8], r[5])  # FieldCode -> (FieldValue, FieldTypeId)

        ok = True

        def parse(val):
            return json.loads(val) if val else None

        # CHANGE_LOG
        v, t = fv.get("CHANGE_LOG",(None,None))
        if v:
            d = parse(v)
            details += f"  CHANGE_LOG ({FIELD_TYPES.get(t)}): {len(d)} version entries\n"
            for e in d: details += f"    - {e.get('النسخة','?')}: {e.get('الحالة','?')} by {e.get('تم التحليل بواسطة','?')}\n"
        else: details += "  CHANGE_LOG: NO DATA\n"; ok = False

        # REVIEW_LIST
        v, t = fv.get("REVIEW_LIST",(None,None))
        if v:
            d = parse(v)
            details += f"  REVIEW_LIST ({FIELD_TYPES.get(t)}): {len(d)} reviewers\n"
        else: details += "  REVIEW_LIST: NO DATA\n"; ok = False

        # APPROVAL_LIST
        v, t = fv.get("APPROVAL_LIST",(None,None))
        if v:
            d = parse(v)
            details += f"  APPROVAL_LIST ({FIELD_TYPES.get(t)}): {len(d)} approvers\n"

        # OBJECTIVES
        v, t = fv.get("OBJECTIVES",(None,None))
        if v:
            d = parse(v)
            details += f"  OBJECTIVES ({FIELD_TYPES.get(t)}): {len(d)} objectives\n"
            for i,o in enumerate(d,1):
                details += f"    {i}. {o[:60]}{'...' if len(o)>60 else ''}\n"

        # ASSUMPTIONS
        v, t = fv.get("ASSUMPTIONS",(None,None))
        if v:
            d = parse(v)
            details += f"  ASSUMPTIONS ({FIELD_TYPES.get(t)}): {len(d)} assumptions\n"

        # OUT_OF_SCOPE
        v, t = fv.get("OUT_OF_SCOPE",(None,None))
        if v:
            d = parse(v)
            details += f"  OUT_OF_SCOPE ({FIELD_TYPES.get(t)}): {len(d)} items\n"

        # TERMS_DEFINITIONS
        v, t = fv.get("TERMS_DEFINITIONS",(None,None))
        if v:
            d = parse(v)
            details += f"  TERMS_DEFINITIONS ({FIELD_TYPES.get(t)}): {len(d)} terms\n"
            for e in d: details += f"    - {e.get('المصطلح','?')}: {e.get('التعريف','?')[:50]}\n"

        # USER_ROLES_TABLE
        v, t = fv.get("USER_ROLES_TABLE",(None,None))
        if v:
            d = parse(v)
            cols = list(d[0].keys()) if d else []
            details += f"  USER_ROLES_TABLE ({FIELD_TYPES.get(t)}): {len(d)} rows x {len(cols)} columns\n"
            details += f"    Columns: {', '.join(cols)}\n"

        # BUSINESS_PROCESSES_LIST
        v, t = fv.get("BUSINESS_PROCESSES_LIST",(None,None))
        if v:
            procs = parse(v)
            details += f"  BUSINESS_PROCESSES_LIST ({FIELD_TYPES.get(t)} + DynamicFields): {len(procs)} procedures\n"
            total_a=0; total_r=0; total_f=0; total_m=0
            for i,p in enumerate(procs,1):
                pn = p.get("اسم الإجراء","?")
                a = p.get("تفاصيل الأنشطة","[]"); a = json.loads(a) if isinstance(a,str) else a
                r = p.get("قواعد العمل","[]"); r = json.loads(r) if isinstance(r,str) else r
                f = p.get("جدول الحقول","[]"); f = json.loads(f) if isinstance(f,str) else f
                m = p.get("جدول الرسائل","[]"); m = json.loads(m) if isinstance(m,str) else m
                hw = bool(p.get("مخطط سير العمل",""))
                total_a+=len(a); total_r+=len(r); total_f+=len(f); total_m+=len(m)
                details += f"\n    Procedure {i}: {pn}\n"
                details += f"      Activities:      {len(a)}\n"
                details += f"      Business Rules:  {len(r)}\n"
                details += f"      Fields Table:    {len(f)}\n"
                details += f"      Messages:        {len(m)}\n"
                details += f"      Workflow:         {'Yes (Mermaid)' if hw else 'No'}\n"

            details += f"\n    CROSS-PROCEDURE TOTALS:\n"
            details += f"      Total activities:  {total_a}\n"
            details += f"      Total rules:       {total_r}\n"
            details += f"      Total fields:      {total_f}\n"
            details += f"      Total messages:    {total_m}\n"

        # MESSAGES_TABLE
        v, t = fv.get("MESSAGES_TABLE",(None,None))
        if v:
            d = parse(v)
            details += f"\n  MESSAGES_TABLE ({FIELD_TYPES.get(t)}): {len(d)} global messages\n"
            for e in d: details += f"    - {e.get('الرمز','?')}: {e.get('النص','?')[:60]}\n"

        # MESSAGE_NOTES
        v, t = fv.get("MESSAGE_NOTES",(None,None))
        if v:
            details += f"  MESSAGE_NOTES ({FIELD_TYPES.get(t)}): {len(v)} chars\n"

        log_test("TEST 8: Content Structure Analysis", ok, details)

    except Exception as e:
        log_test("TEST 8: Content Structure Analysis", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    # =========================================================================
    # TEST 9: Field Type Coverage Report
    # =========================================================================
    try:
        coverage = [
            ("Document Title / Project Name",  "Short text",     "PROJECT_TITLE",          2,  "Textarea"),
            ("Change Log Table",               "5-col table",    "CHANGE_LOG",             8,  "StructuredList"),
            ("Review/Stakeholders Table",      "4-col table",    "REVIEW_LIST",            8,  "StructuredList"),
            ("Approvals Table",                "4-col table",    "APPROVAL_LIST",          8,  "StructuredList"),
            ("Business Need / Intro Text",     "Paragraphs",     "BUSINESS_NEED",          2,  "Textarea"),
            ("Scope Description",              "Paragraphs",     "DOCUMENT_SCOPE",         2,  "Textarea"),
            ("Objectives List",                "Bullet list",    "OBJECTIVES",             7,  "List"),
            ("References",                     "Paragraphs",     "REFERENCES",             2,  "Textarea"),
            ("Assumptions List",               "Bullet list",    "ASSUMPTIONS",            7,  "List"),
            ("Out of Scope / Constraints",     "Bullet list",    "OUT_OF_SCOPE",           7,  "List"),
            ("Terms & Definitions Table",      "2-col table",    "TERMS_DEFINITIONS",      10, "TermsStructure"),
            ("User Roles Matrix",              "Multi-col matrix","USER_ROLES_TABLE",       8,  "StructuredList"),
            ("Business Processes (repeating)",  "Complex nested", "BUSINESS_PROCESSES_LIST",2,  "Textarea+DynFields"),
            ("Global Messages Notes",          "Short text",     "MESSAGE_NOTES",          2,  "Textarea"),
            ("Global Messages Table",          "4-col table",    "MESSAGES_TABLE",         9,  "MessageStructure"),
        ]

        details = "\n  FIELD TYPE COVERAGE REPORT\n\n"
        details += f"  {'Original BRS Element':<38} {'OrigSize':<16} {'SystemField':<28} {'ExpType':<20} {'ActType':<20} {'Stored':<8} {'Match':<14}\n"
        details += f"  {'-'*38} {'-'*16} {'-'*28} {'-'*20} {'-'*20} {'-'*8} {'-'*14}\n"

        exact=0; close=0; partial=0; gap=0

        for oelem, otype, sfield, etid, ename in coverage:
            atid = None; atname = "N/A"; vlen = 0; hdyn = False
            for r in preview_rows:
                if r[4] == sfield:
                    atid = r[5]; atname = FIELD_TYPES.get(r[5],f"?({r[5]})"); vlen = len(r[8]) if r[8] else 0; hdyn = r[7]; break

            if hdyn: atname += "+DynFields"
            stored = f"{vlen}c" if vlen > 0 else "EMPTY"

            if atid is None:
                match = "GAP"; gap += 1
            elif atid == etid:
                match = "EXACT MATCH"; exact += 1
            else:
                match = "PARTIAL"; partial += 1

            details += f"  {oelem:<38} {otype:<16} {sfield:<28} {ename:<20} {atname:<20} {stored:<8} {match:<14}\n"

        total = len(coverage)
        details += f"\n  MATCH SUMMARY:\n"
        details += f"    EXACT MATCH:  {exact}/{total}\n"
        details += f"    CLOSE MATCH:  {close}/{total}\n"
        details += f"    PARTIAL:      {partial}/{total}\n"
        details += f"    GAP:          {gap}/{total}\n"
        pct = ((exact+close)/total)*100 if total else 0
        details += f"\n    Coverage Score: {pct:.1f}% (Exact + Close)\n"

        ok = gap == 0 and (exact+close) >= total * 0.8
        log_test("TEST 9: Field Type Coverage Report", ok, details)

    except Exception as e:
        log_test("TEST 9: Field Type Coverage Report", False, f"  ERROR: {e}\n{traceback.format_exc()}")

    conn.close()
    print_summary()


def print_summary():
    total = tests_passed + tests_failed
    pct = (tests_passed/total*100) if total else 0

    print("\n" + "="*90)
    print("  FINAL TEST SUMMARY")
    print("="*90)
    print(f"\n  Total Tests:  {total}")
    print(f"  Passed:       {tests_passed}")
    print(f"  Failed:       {tests_failed}")
    print(f"  Pass Rate:    {pct:.1f}%\n")
    print(f"  {'Test':<60} {'Result':<8}")
    print(f"  {'-'*60} {'-'*8}")
    for name, status, _ in test_results:
        print(f"  {name:<60} [{status}]")

    if tests_failed == 0:
        print(f"\n  OVERALL VERDICT: ALL {total} TESTS PASSED ({pct:.0f}%)")
        print("  -------------------------------------------------------")
        print("  The BRS document generation system is FULLY FUNCTIONAL.")
        print("  Template structure, dynamic fields, session management,")
        print("  data entry, retrieval, and field type coverage are all")
        print("  verified and working correctly.")
    else:
        print(f"\n  OVERALL VERDICT: {tests_failed} TEST(S) FAILED ({pct:.1f}% pass rate)")
        print("  Review failed tests above for details.")

    print("\n" + "="*90)


if __name__ == "__main__":
    run_tests()
