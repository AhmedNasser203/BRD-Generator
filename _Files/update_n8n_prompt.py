import sqlite3, sys, json
sys.stdout.reconfigure(encoding='utf-8')

new_prompt = (
    "=## المهمة\n"
    "أنشئ وثيقة متطلبات أعمال كاملة ومفصلة بصيغة JSON بناءً على الوصف أدناه.\n\n"
    "## الوصف المقدم من المستخدم\n"
    "{{ $json.brief }}\n\n"
    "## التعليمات التكميلية\n"
    "{{ $json.instructions }}\n\n"
    "## هيكل القالب المطلوب\n"
    "{{ $json.templateStructure }}\n\n"
    "## قواعد الاستجابة الإلزامية\n"
    "1. الرد يجب أن يكون JSON خالصاً بدون أي نص قبله أو بعده\n"
    "2. ابدأ مباشرةً بـ { ولا تستخدم ``` أو أي غلاف\n"
    "3. اتبع بنية JSON المحددة في هيكل القالب بدقة تامة\n"
    "4. استخدم أسماء الأقسام والحقول (code) بالضبط كما وردت في هيكل القالب\n"
    "5. لكل قسم يحتوي على DynamicFields (إجراءات العمل)، أنشئ مصفوفة JSON تحتوي على 3 إجراءات على الأقل\n"
    "6. كل إجراء يجب أن يحتوي على: اسم الإجراء، مخطط سير عمل الإجراء (Mermaid)، وصف الإجراء، تفاصيل الأنشطة (5-10 أنشطة)، قواعد العمل (5-8 قواعد)، جدول الحقول (4-8 حقول)، جدول الرسائل (6-12 رسالة)\n"
    "7. مخطط سير العمل: أنشئ كود Mermaid flowchart TD صحيح يغطي المسار الرئيسي والبديل\n"
    "8. استخدم الترميز الصحيح: ACT-XXX للأنشطة، BR-XXX لقواعد العمل، MSG-XXX للرسائل، FLD-XXX للحقول\n"
    "9. اكتب جميع المحتوى بالعربية الفصحى المهنية\n"
    "10. لا تختصر أو تكتفِ بمثال — أنشئ محتوى حقيقياً وكاملاً لكل حقل\n\n"
    "## مثال لبنية JSON المطلوبة\n"
    '{"sections":{"BASIC_INFO":{"PROJECT_TITLE":"اسم المشروع"},'
    '"GENERAL_INTRO":{"BUSINESS_NEED":"وصف مفصل...","OBJECTIVES":["هدف 1","هدف 2"]},'
    '"USER_ROLES":{"USER_ROLES_TABLE":[{"الصلاحية":"تسجيل الدخول","مقدم الطلب":"يملك","مدير الإدارة":"يملك"}]},'
    '"BUSINESS_PROCESSES":{"BUSINESS_PROCESSES_LIST":[{"اسم الإجراء":"تقديم طلب التسجيل",'
    '"مخطط سير عمل الإجراء":"flowchart TD\\n    ACT001[البداية] --> ACT002[تعبئة البيانات]\\n    ACT002 --> ACT003{التحقق}\\n    ACT003 -->|ناجح| ACT004[إرسال]\\n    ACT003 -->|خطأ| ACT002",'
    '"وصف الإجراء":"يهدف هذا الإجراء إلى...",'
    '"تفاصيل الأنشطة":[{"رمز النشاط":"ACT001","عنوان النشاط":"تسجيل الدخول","الدور":"مقدم الطلب","المدخلات":"بيانات النفاذ الوطني","المخرجات":"جلسة مصادق عليها","الوصف":"يقوم المستخدم بتسجيل الدخول عبر النفاذ الوطني الموحد","نقاط التكامل":"نفاذ الوطني الموحد","متطلبات التقارير":"لا يوجد","ملاحظات":"إجباري قبل أي إجراء"}],'
    '"قواعد العمل":["BR-001: يجب أن يكون المستخدم مسجلاً في النفاذ الوطني الموحد قبل تقديم الطلب"],'
    '"جدول الحقول":[{"عنوان الحقل":"رقم السجل التجاري","نوع الحقل":"نص","إجباري؟":"نعم","ملاحظات":"10 أرقام","الرسائل":"MSG-001"}],'
    '"جدول الرسائل":[{"الرمز":"MSG-001","النص":"تم تقديم الطلب بنجاح","النوع":"نجاح","القناة":"شاشة + بريد إلكتروني"}]}]}}}'
)

conn = sqlite3.connect('C:/Users/anali/.n8n/database.sqlite')
cursor = conn.cursor()

cursor.execute('SELECT nodes FROM workflow_entity WHERE id = ?', ('GkrswoVWmeQKuxkm',))
row = cursor.fetchone()
if not row:
    print('ERROR: Workflow not found')
    conn.close()
    exit(1)

nodes = json.loads(row[0])
updated = False
for node in nodes:
    if node.get('name') == 'AI Generate BRD':
        node['parameters']['text'] = new_prompt
        updated = True
        print('Updated node: AI Generate BRD')
        print('New prompt length:', len(new_prompt), 'chars')

if updated:
    cursor.execute('UPDATE workflow_entity SET nodes = ? WHERE id = ?',
                   (json.dumps(nodes, ensure_ascii=False), 'GkrswoVWmeQKuxkm'))
    conn.commit()
    print('SUCCESS: n8n workflow updated in SQLite')
else:
    print('WARNING: AI Generate BRD node not found')

conn.close()
