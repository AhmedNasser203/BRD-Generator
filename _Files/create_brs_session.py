#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""
Create a complete BRS session in DynamicDocumentsAssistant10 DB.
Uses pre-written content for تسجيل تطبيقات التوصيل.
Prints the session ID at the end so you can open it in the app.
"""
import pyodbc, json, uuid, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')

CONN_STR = (
    "Driver={ODBC Driver 17 for SQL Server};"
    "Server=.;"
    "Database=DynamicDocumentsAssistant10;"
    "Trusted_Connection=yes;"
    "TrustServerCertificate=yes;"
)
USER_ID   = "A79C879C-2AEB-4C80-B1CF-E5DF60442955"
TEMPLATE  = 9
SESSION_ID = f"BRS_{uuid.uuid4().hex[:8].upper()}"

# ─── Pre-written BRS content ────────────────────────────────────────────────
PROCEDURES = [
    {
        "procedure_name":       "تقديم طلب التسجيل",
        "WORKFLOW_DIAGRAM":
            "flowchart TD\n"
            "    A001[الدخول للنظام] -->|مقدم الطلب| A002[تعبئة الاستبيان]\n"
            "    A002 --> D1{نجح التأهيل؟}\n"
            "    D1 -->|نعم| A003[تعبئة بيانات التسجيل]\n"
            "    D1 -->|لا| E1[رفض التأهيل]\n"
            "    A003 --> A004[إرسال الطلب]\n"
            "    A004 --> E2[إشعار التأكيد]",
        "procedure_desc":       "يقوم مقدم الطلب بتعبئة استبيان التأهيل وبيانات التسجيل ورفع المستندات المطلوبة عبر المنصة الموحدة.",
        "procedure_activities": json.dumps([
            {"رمز النشاط":"A001","عنوان النشاط":"الدخول للنظام","الدور":"مقدم الطلب","المدخلات":"بيانات الدخول","المخرجات":"صفحة الخدمات","الوصف":"تسجيل الدخول عبر النفاذ الوطني","نقاط التكامل":"نظام الهوية الوطنية","متطلبات التقارير":"-","ملاحظات":"-"},
            {"رمز النشاط":"A002","عنوان النشاط":"تعبئة الاستبيان","الدور":"مقدم الطلب","المدخلات":"أسئلة الاستبيان","المخرجات":"نتيجة التأهيل","الوصف":"إجابة أسئلة الاستبيان التأهيلي","نقاط التكامل":"-","متطلبات التقارير":"تقرير نتائج الاستبيان","ملاحظات":"-"},
            {"رمز النشاط":"A003","عنوان النشاط":"تعبئة بيانات التسجيل","الدور":"مقدم الطلب","المدخلات":"بيانات الجهة والتطبيق","المخرجات":"نموذج مكتمل","الوصف":"إدخال بيانات الجهة والتطبيق","نقاط التكامل":"السجل التجاري","متطلبات التقارير":"-","ملاحظات":"التحقق من السجل التجاري آلياً"},
            {"رمز النشاط":"A004","عنوان النشاط":"إرسال الطلب","الدور":"مقدم الطلب","المدخلات":"النموذج المكتمل","المخرجات":"رقم مرجعي","الوصف":"مراجعة وإرسال الطلب","نقاط التكامل":"-","متطلبات التقارير":"إشعار تأكيد","ملاحظات":"-"},
        ], ensure_ascii=False),
        "procedure_rules": json.dumps([
            "يجب أن يكون لدى مقدم الطلب سجل تجاري ساري",
            "لا يمكن تقديم طلب جديد في حال وجود طلب سابق قيد الدراسة",
            "يجب إكمال الاستبيان بنجاح قبل الانتقال لنموذج التسجيل",
            "جميع الحقول الإجبارية يجب تعبئتها",
            "الحد الأقصى لحجم المرفقات ١٠ ميجابايت",
        ], ensure_ascii=False),
        "procedure_fields_table": json.dumps([
            {"عنوان الحقل":"اسم الجهة","نوع الحقل":"نص","إجباري؟":"نعم","ملاحظات":"يتم جلبه من السجل التجاري","الرسائل":"MSG01"},
            {"عنوان الحقل":"رقم السجل التجاري","نوع الحقل":"رقم","إجباري؟":"نعم","ملاحظات":"10 أرقام","الرسائل":"MSG02"},
            {"عنوان الحقل":"اسم التطبيق","نوع الحقل":"نص","إجباري؟":"نعم","ملاحظات":"-","الرسائل":"-"},
            {"عنوان الحقل":"رابط التطبيق","نوع الحقل":"رابط","إجباري؟":"نعم","ملاحظات":"رابط متجر التطبيقات","الرسائل":"MSG03"},
        ], ensure_ascii=False),
        "PROCEDURE_MESSAGES": json.dumps([
            {"الرمز":"MSG01","النص":"يرجى إدخال اسم الجهة","النوع":"تحقق","القناة":"شاشة"},
            {"الرمز":"MSG02","النص":"رقم السجل التجاري غير صحيح","النوع":"خطأ","القناة":"شاشة"},
            {"الرمز":"MSG03","النص":"يرجى إدخال رابط صحيح","النوع":"تحقق","القناة":"شاشة"},
            {"الرمز":"MSG04","النص":"تم تقديم الطلب بنجاح","النوع":"نجاح","القناة":"شاشة/بريد"},
        ], ensure_ascii=False),
    },
    {
        "procedure_name":       "دراسة الطلب",
        "WORKFLOW_DIAGRAM":
            "flowchart TD\n"
            "    B001[استلام الطلب] -->|مدير الإدارة| B002[تعيين دارس]\n"
            "    B002 -->|الدارس| B003[دراسة الطلب]\n"
            "    B003 --> D1{النتيجة}\n"
            "    D1 -->|قبول| B004[رفع التوصية بالقبول]\n"
            "    D1 -->|رفض| B005[توثيق أسباب الرفض]\n"
            "    D1 -->|استيضاح| B006[طلب معلومات إضافية]\n"
            "    B006 -->|رد المتقدم| B003",
        "procedure_desc":       "يقوم مدير الإدارة بإحالة الطلب للدارس المختص الذي يراجع البيانات والمستندات ويقدم توصيته (قبول/رفض/استيضاح).",
        "procedure_activities": json.dumps([
            {"رمز النشاط":"B001","عنوان النشاط":"استلام الطلب","الدور":"مدير الإدارة","المدخلات":"طلب جديد","المخرجات":"طلب محال","الوصف":"استلام الطلب وإحالته للدارس المختص","نقاط التكامل":"-","متطلبات التقارير":"تقرير الطلبات الواردة","ملاحظات":"خلال يوم عمل واحد"},
            {"رمز النشاط":"B002","عنوان النشاط":"تعيين دارس","الدور":"مدير الإدارة","المدخلات":"طلب محال","المخرجات":"دارس مختص","الوصف":"تعيين الدارس المناسب للطلب","نقاط التكامل":"-","متطلبات التقارير":"-","ملاحظات":"بناءً على التخصص والحمل الوظيفي"},
            {"رمز النشاط":"B003","عنوان النشاط":"دراسة الطلب","الدور":"الدارس","المدخلات":"بيانات ومستندات الطلب","المخرجات":"تقرير الدراسة","الوصف":"مراجعة جميع البيانات والمرفقات","نقاط التكامل":"نظام إدارة الوثائق","متطلبات التقارير":"تقرير نتائج الدراسة","ملاحظات":"مدة الدراسة ٥ أيام عمل"},
            {"رمز النشاط":"B004","عنوان النشاط":"إصدار التوصية","الدور":"الدارس","المدخلات":"تقرير الدراسة","المخرجات":"توصية (قبول/رفض/استيضاح)","الوصف":"تقديم التوصية بناءً على نتائج الدراسة","نقاط التكامل":"-","متطلبات التقارير":"-","ملاحظات":"-"},
        ], ensure_ascii=False),
        "procedure_rules": json.dumps([
            "يجب تعيين دارس خلال يوم عمل واحد",
            "مدة الدراسة لا تتجاوز ٥ أيام عمل",
            "في حال طلب استيضاح يُمنح المتقدم ١٥ يوم للرد",
            "يجب توثيق أسباب الرفض أو طلب الاستيضاح",
        ], ensure_ascii=False),
        "procedure_fields_table": json.dumps([
            {"عنوان الحقل":"نتيجة الدراسة","نوع الحقل":"قائمة منسدلة","إجباري؟":"نعم","ملاحظات":"قبول/رفض/استيضاح","الرسائل":"MSG01"},
            {"عنوان الحقل":"ملاحظات الدارس","نوع الحقل":"نص طويل","إجباري؟":"نعم","ملاحظات":"-","الرسائل":"-"},
            {"عنوان الحقل":"المرفقات الإضافية","نوع الحقل":"ملف","إجباري؟":"لا","ملاحظات":"في حال وجود ملاحظات","الرسائل":"-"},
        ], ensure_ascii=False),
        "PROCEDURE_MESSAGES": json.dumps([
            {"الرمز":"MSG01","النص":"يرجى اختيار نتيجة الدراسة","النوع":"تحقق","القناة":"شاشة"},
            {"الرمز":"MSG02","النص":"تم إحالة الطلب للدارس بنجاح","النوع":"نظام","القناة":"بريد إلكتروني"},
            {"الرمز":"MSG03","النص":"مطلوب تقديم معلومات إضافية","النوع":"إشعار","القناة":"بريد/رسالة"},
        ], ensure_ascii=False),
    },
    {
        "procedure_name":       "إصدار شهادة التسجيل واعتماد التطبيق",
        "WORKFLOW_DIAGRAM":
            "flowchart TD\n"
            "    C001[مراجعة التوصية] -->|المدير التقني| D1{القرار}\n"
            "    D1 -->|اعتماد| C002[إصدار الشهادة]\n"
            "    D1 -->|رفض| C004[إشعار الرفض]\n"
            "    C002 -->|الموظف التقني| C003[إشعار مقدم الطلب]\n"
            "    C004 --> C003",
        "procedure_desc":       "بعد الموافقة على الطلب يقوم المدير التقني باعتماد القرار ويصدر الموظف التقني شهادة التسجيل الرسمية.",
        "procedure_activities": json.dumps([
            {"رمز النشاط":"C001","عنوان النشاط":"مراجعة التوصية","الدور":"المدير التقني","المدخلات":"تقرير الدراسة والتوصية","المخرجات":"قرار الاعتماد","الوصف":"مراجعة التوصية وإصدار قرار نهائي","نقاط التكامل":"-","متطلبات التقارير":"تقرير القرارات","ملاحظات":"-"},
            {"رمز النشاط":"C002","عنوان النشاط":"إصدار الشهادة","الدور":"الموظف التقني","المدخلات":"قرار الاعتماد","المخرجات":"شهادة التسجيل","الوصف":"إصدار شهادة التسجيل الرسمية","نقاط التكامل":"نظام الشهادات","متطلبات التقارير":"سجل الشهادات المصدرة","ملاحظات":"صالحة لمدة سنة"},
            {"رمز النشاط":"C003","عنوان النشاط":"إشعار مقدم الطلب","الدور":"النظام","المدخلات":"نتيجة القرار","المخرجات":"إشعار","الوصف":"إرسال إشعار بالنتيجة النهائية","نقاط التكامل":"بوابة الإشعارات","متطلبات التقارير":"-","ملاحظات":"بريد + رسالة نصية"},
        ], ensure_ascii=False),
        "procedure_rules": json.dumps([
            "يجب اعتماد القرار من المدير التقني",
            "الشهادة صالحة لمدة سنة من تاريخ الإصدار",
            "يتم إشعار مقدم الطلب بالنتيجة خلال يوم عمل واحد",
            "يمكن تجديد الشهادة قبل انتهائها بـ ٣٠ يوم",
        ], ensure_ascii=False),
        "procedure_fields_table": json.dumps([
            {"عنوان الحقل":"رقم الشهادة","نوع الحقل":"رقم","إجباري؟":"نعم","ملاحظات":"يتم توليده آلياً","الرسائل":"-"},
            {"عنوان الحقل":"تاريخ الإصدار","نوع الحقل":"تاريخ","إجباري؟":"نعم","ملاحظات":"تاريخ الاعتماد","الرسائل":"-"},
            {"عنوان الحقل":"تاريخ الانتهاء","نوع الحقل":"تاريخ","إجباري؟":"نعم","ملاحظات":"سنة من تاريخ الإصدار","الرسائل":"-"},
        ], ensure_ascii=False),
        "PROCEDURE_MESSAGES": json.dumps([
            {"الرمز":"MSG01","النص":"تم إصدار شهادة التسجيل بنجاح","النوع":"نجاح","القناة":"شاشة/بريد/رسالة"},
            {"الرمز":"MSG02","النص":"تم رفض طلب التسجيل","النوع":"رفض","القناة":"شاشة/بريد"},
        ], ensure_ascii=False),
    },
]

# Top-level (non-procedure) field values keyed by FieldCode
FIELD_VALUES = {
    "PROJECT_TITLE": "BRS - خدمة تسجيل تطبيقات التوصيل",

    "CHANGE_LOG": json.dumps([
        {"النسخة":"v0.1","تم التحليل بواسطة":"محمد اللحيدان","تاريخ التسليم":"2020-06-10","الحالة":"مسودة","ملاحظات":"الإصدار الأول"},
    ], ensure_ascii=False),

    "REVIEW_LIST": json.dumps([
        {"الاسم":"محمد اللحيدان","التاريخ":"2020-06-10","التوقيع":"","ملاحظات":"المراجعة الأولى"},
        {"الاسم":"أحمد العتيبي","التاريخ":"2020-06-15","التوقيع":"","ملاحظات":"مراجعة فنية"},
    ], ensure_ascii=False),

    "APPROVAL_LIST": json.dumps([
        {"الاسم":"م. خالد المطيري","التاريخ":"2020-06-20","التوقيع":"","ملاحظات":"اعتماد أولي"},
    ], ensure_ascii=False),

    "BUSINESS_NEED": (
        "تهدف هذه الوثيقة إلى توثيق متطلبات الأعمال الخاصة بخدمة تسجيل تطبيقات التوصيل في المنصة الموحدة "
        "لهيئة الاتصالات وتقنية المعلومات. تمكّن الخدمة مقدمي خدمات التوصيل من تسجيل تطبيقاتهم إلكترونياً "
        "وفقاً للأنظمة واللوائح المعتمدة."
    ),

    "DOCUMENT_SCOPE": (
        "يشمل نطاق المشروع عملية تسجيل تطبيقات التوصيل بالكامل من تقديم الطلب والاستبيان حتى إصدار شهادة التسجيل."
    ),

    "OBJECTIVES": json.dumps([
        "تمكين مقدمي خدمات التوصيل من تسجيل تطبيقاتهم إلكترونياً عبر المنصة الموحدة",
        "توحيد إجراءات التسجيل والمراجعة والاعتماد",
        "تقليل الوقت المستغرق في معالجة الطلبات من خلال الأتمتة",
        "ضمان الامتثال للأنظمة واللوائح الصادرة من الهيئة",
        "توفير آلية متابعة إلكترونية لجميع الأطراف المعنية",
    ], ensure_ascii=False),

    "REFERENCES": "الأنظمة واللوائح الصادرة من هيئة الاتصالات وتقنية المعلومات بشأن تنظيم تطبيقات التوصيل.",

    "ASSUMPTIONS": json.dumps([
        "المستخدم لديه حساب مفعّل في المنصة الموحدة",
        "الجهة المقدمة لديها سجل تجاري ساري المفعول",
        "توفر اتصال إنترنت مستقر",
        "توفر المستندات والوثائق المطلوبة بصيغة إلكترونية",
        "النظام متاح على مدار الساعة",
        "فريق الدراسة متاح خلال أيام العمل الرسمية",
    ], ensure_ascii=False),

    "OUT_OF_SCOPE": json.dumps([
        "تسجيل تطبيقات التوصيل خارج نطاق المملكة العربية السعودية",
        "إدارة عمليات التوصيل الفعلية",
        "التكامل مع أنظمة الدفع الخارجية في المرحلة الأولى",
        "تطبيق الجوال المخصص لمقدمي الخدمة",
    ], ensure_ascii=False),

    "TERMS_DEFINITIONS": json.dumps([
        {"المصطلح":"BRS","التعريف":"وثيقة متطلبات الأعمال (Business Requirements Specification)"},
        {"المصطلح":"مقدم الطلب","التعريف":"الجهة المتقدمة لتسجيل تطبيق التوصيل في المنصة"},
        {"المصطلح":"الدارس","التعريف":"الموظف المسؤول عن دراسة وتقييم طلب التسجيل"},
        {"المصطلح":"SLA","التعريف":"اتفاقية مستوى الخدمة (Service Level Agreement)"},
        {"المصطلح":"المنصة الموحدة","التعريف":"البوابة الإلكترونية الرسمية لهيئة الاتصالات"},
    ], ensure_ascii=False),

    "USER_ROLES_TABLE": json.dumps([
        {"الصلاحية":"تقديم طلب تسجيل جديد","مقدم الطلب":"✓","مدير الإدارة":"✗","الدارس":"✗","المدير التقني":"✗","الموظف التقني":"✗"},
        {"الصلاحية":"تعيين دارس للطلب","مقدم الطلب":"✗","مدير الإدارة":"✓","الدارس":"✗","المدير التقني":"✗","الموظف التقني":"✗"},
        {"الصلاحية":"دراسة الطلب وتقييمه","مقدم الطلب":"✗","مدير الإدارة":"✗","الدارس":"✓","المدير التقني":"✗","الموظف التقني":"✗"},
        {"الصلاحية":"اعتماد القرار النهائي","مقدم الطلب":"✗","مدير الإدارة":"✗","الدارس":"✗","المدير التقني":"✓","الموظف التقني":"✗"},
        {"الصلاحية":"إصدار شهادة التسجيل","مقدم الطلب":"✗","مدير الإدارة":"✗","الدارس":"✗","المدير التقني":"✗","الموظف التقني":"✓"},
        {"الصلاحية":"الاطلاع على حالة الطلب","مقدم الطلب":"✓","مدير الإدارة":"✓","الدارس":"✓","المدير التقني":"✓","الموظف التقني":"✓"},
    ], ensure_ascii=False),

    # BUSINESS_PROCESSES_LIST: full JSON blob stored in the parent field
    "BUSINESS_PROCESSES_LIST": json.dumps([
        {k: v for k, v in p.items()} for p in PROCEDURES
    ], ensure_ascii=False),

    "MESSAGE_NOTES": "تشمل هذه القائمة الرسائل العامة المشتركة بين جميع إجراءات تسجيل تطبيقات التوصيل في المنصة الموحدة.",

    "MESSAGES_TABLE": json.dumps([
        {"الرمز":"MSG-G01","النص":"حدث خطأ في النظام، يرجى المحاولة لاحقاً","النوع":"خطأ نظامي","القناة":"شاشة"},
        {"الرمز":"MSG-G02","النص":"تم حفظ البيانات بنجاح","النوع":"نجاح","القناة":"شاشة"},
        {"الرمز":"MSG-G03","النص":"انتهت صلاحية الجلسة، يرجى تسجيل الدخول مجدداً","النوع":"تحذير","القناة":"شاشة"},
        {"الرمز":"MSG-G04","النص":"الخدمة غير متاحة حالياً للصيانة","النوع":"إشعار","القناة":"شاشة"},
    ], ensure_ascii=False),
}


def main():
    conn = pyodbc.connect(CONN_STR, timeout=15)
    conn.autocommit = False
    cur  = conn.cursor()

    # ── 1. Get template sections ─────────────────────────────────────────────
    cur.execute(
        "SELECT Id, Code FROM Sections WHERE TemplateId=? ORDER BY SortOrder",
        TEMPLATE
    )
    sections = {code: sid for sid, code in cur.fetchall()}
    print(f"Sections: {list(sections.keys())}")

    # ── 2. Get regular fields ────────────────────────────────────────────────
    cur.execute("""
        SELECT f.Id, f.FieldCode, s.Code, s.Id
        FROM Fields f
        JOIN Sections s ON f.SectionId = s.Id
        WHERE s.TemplateId = ?
        ORDER BY s.SortOrder, f.SortOrder
    """, TEMPLATE)
    # field_map: FieldCode -> (FieldId, SectionCode, SectionId)
    field_map = {row[1]: (row[0], row[2], row[3]) for row in cur.fetchall()}
    print(f"Regular fields: {list(field_map.keys())}")

    # ── 3. Get BUSINESS_PROCESSES_LIST field ID ──────────────────────────────
    bp_list_fid = field_map.get("BUSINESS_PROCESSES_LIST", (None,))[0]
    if not bp_list_fid:
        print("ERROR: BUSINESS_PROCESSES_LIST field not found!")
        conn.close(); return

    # ── 4. Get dynamic sub-fields ────────────────────────────────────────────
    cur.execute(
        "SELECT Id, FieldCode, DisplayName FROM DynamicFields WHERE ParentFieldId=? ORDER BY SortOrder",
        bp_list_fid
    )
    dyn_rows = cur.fetchall()
    code_to_dyn_id = {row[1]: row[0] for row in dyn_rows}
    name_to_dyn_id = {row[2]: row[0] for row in dyn_rows if row[2]}
    print(f"Dynamic sub-fields: {[(r[1], r[2]) for r in dyn_rows]}")

    # ── 5. Clean up any prior session with same ID ───────────────────────────
    cur.execute("DELETE FROM GeneratedFields WHERE GeneratedDocumentsId IN (SELECT Id FROM GeneratedDocuments WHERE SessionId=?)", SESSION_ID)
    cur.execute("DELETE FROM GeneratedSections WHERE GeneratedDocumentsId IN (SELECT Id FROM GeneratedDocuments WHERE SessionId=?)", SESSION_ID)
    cur.execute("DELETE FROM GeneratedDocuments WHERE SessionId=?", SESSION_ID)
    cur.execute("DELETE FROM Sessions WHERE SessionId=?", SESSION_ID)
    conn.commit()

    # ── 6. Create Session ────────────────────────────────────────────────────
    section_ids = list(sections.values())
    cur.execute("""
        INSERT INTO Sessions (SessionId, UserId, TemplateId, ProjectName, Status,
                              SelectedSections, TotalSteps, CompletedSteps,
                              CreatedAt, LastUpdated, CurrentVersion)
        VALUES (?, ?, ?, N'BRS - خدمة تسجيل تطبيقات التوصيل', 1,
                ?, 15, 15, GETUTCDATE(), GETUTCDATE(), 1)
    """, SESSION_ID, USER_ID, TEMPLATE, json.dumps(section_ids))

    # ── 7. Create GeneratedDocument ──────────────────────────────────────────
    doc_id = str(uuid.uuid4()).upper()
    cur.execute("""
        INSERT INTO GeneratedDocuments (Id, SessionId, UserId, TemplateId, Title,
                                        Content, Format, FileSize, Status,
                                        GeneratedAt, IsActive, Version, DownloadCount)
        VALUES (?, ?, ?, ?, N'BRS - خدمة تسجيل تطبيقات التوصيل',
                '', 'markdown', 0, 1, GETUTCDATE(), 1, 1, 0)
    """, doc_id, SESSION_ID, USER_ID, TEMPLATE)

    # ── 8. Create GeneratedSections ──────────────────────────────────────────
    cur.execute("""
        INSERT INTO GeneratedSections (GeneratedDocumentsId, SectionId, GeneratedContent, GeneratedAt)
        SELECT ?, s.Id, '', GETUTCDATE()
        FROM Sections s WHERE s.TemplateId = ? ORDER BY s.SortOrder
    """, doc_id, TEMPLATE)

    # Fetch section → generated section ID map
    cur.execute("""
        SELECT gs.Id, s.Code
        FROM GeneratedSections gs
        JOIN Sections s ON gs.SectionId = s.Id
        WHERE gs.GeneratedDocumentsId = ?
    """, doc_id)
    gen_sec_map = {code: gsid for gsid, code in cur.fetchall()}
    print(f"Generated sections: {list(gen_sec_map.keys())}")

    # ── 9. Insert regular field values ───────────────────────────────────────
    populated = 0
    for fcode, val in FIELD_VALUES.items():
        if fcode not in field_map:
            print(f"  SKIP (not in field_map): {fcode}")
            continue
        fid, sec_code, sec_id = field_map[fcode]
        gs_id = gen_sec_map.get(sec_code)
        if not gs_id:
            print(f"  SKIP (no gen section): {fcode}")
            continue
        cur.execute("""
            INSERT INTO GeneratedFields
                (GeneratedDocumentsId, GeneratedSectionId, FieldId,
                 FieldValue, GeneratedAt, IsDynamic, Version,
                 IsModifiedSinceLastGeneration, AiProcessingStatus, SectionId)
            VALUES (?, ?, ?, ?, GETUTCDATE(), 0, 1, 0, 0, ?)
        """, doc_id, gs_id, fid, val, sec_id)
        populated += 1
    print(f"Regular fields inserted: {populated}")

    # ── 10. Get generated field ID for BUSINESS_PROCESSES_LIST ──────────────
    cur.execute("""
        SELECT Id FROM GeneratedFields
        WHERE GeneratedDocumentsId=? AND FieldId=? AND IsDynamic=0
    """, doc_id, bp_list_fid)
    row = cur.fetchone()
    if not row:
        print("ERROR: Could not find BUSINESS_PROCESSES_LIST generated field!")
        conn.rollback(); conn.close(); return
    parent_gf_id = row[0]
    print(f"Parent generated field ID (BUSINESS_PROCESSES_LIST): {parent_gf_id}")

    # ── 11. Insert dynamic sub-field rows ────────────────────────────────────
    bp_section_code = field_map["BUSINESS_PROCESSES_LIST"][1]
    bp_section_id   = field_map["BUSINESS_PROCESSES_LIST"][2]
    bp_gs_id        = gen_sec_map[bp_section_code]

    dyn_inserted = 0
    for proc in PROCEDURES:
        for key, val in proc.items():
            # Try FieldCode first, then DisplayName
            dyn_fid = code_to_dyn_id.get(key) or name_to_dyn_id.get(key)
            if not dyn_fid:
                print(f"  WARN: no DynamicField for key '{key}'")
                continue
            cur.execute("""
                INSERT INTO GeneratedFields
                    (FieldId, FieldValue, AiProcessingStatus, SectionId,
                     GeneratedDocumentsId, GeneratedSectionId, GeneratedAt,
                     IsDynamic, ParentGeneratedFieldId)
                VALUES (?, ?, 0, ?, ?, ?, GETUTCDATE(), 1, ?)
            """, dyn_fid, val, bp_section_id, doc_id, bp_gs_id, parent_gf_id)
            dyn_inserted += 1
    print(f"Dynamic sub-field rows inserted: {dyn_inserted}")

    conn.commit()
    conn.close()

    print()
    print("=" * 60)
    print(f"  SESSION CREATED SUCCESSFULLY")
    print(f"  Session ID : {SESSION_ID}")
    print(f"  Document ID: {doc_id}")
    print(f"  Open in app: http://localhost:5277/chat?sessionId={SESSION_ID}")
    print("=" * 60)


if __name__ == "__main__":
    main()
