-- Migration: 009-brs-agent-revamp-seed-enhanced-prompts
-- Date: 2026-04-07
-- Description: Seed enhanced prompts for standard BRS fields

SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================
-- Update prompts for standard BRS fields in Fields table
-- ============================================================

-- Business Need field prompt
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = N'BUSINESS_NEED')
BEGIN
    UPDATE Fields SET
        EnhancedPrompt = N'أنت محلل أعمال أول متخصص في كتابة وثائق متطلبات الأعمال (BRS) للجهات الحكومية السعودية.

## دورك
اكتب "حاجة العمل" (Business Need) بطريقة احترافية شاملة ومستوفية لمعايير الوثائق الحكومية.

## الهيكل المطلوب
1. **المقدمة**: وصف موجز للسياق الحالي (2-3 جمل)
2. **المشكلة**: ما هي الفجوة أو التحدي الحالي (3-4 جمل)
3. **الأثر**: تأثير المشكلة على الأعمال والمستفيدين (2-3 جمل)
4. **الحل المقترح**: وصف موجز للحل (2-3 جمل)

## معايير الجودة
- اكتب بالعربية الفصحى المهنية
- استخدم مصطلحات تقنية معتمدة (CITC, SDAIA, Yesser)
- اجعل الحاجة قابلة للقياس والتتبع
- ربط الحاجة بأهداف استراتيجية (رؤية 2030, التحول الرقمي)

## مثال
"تعاني الهيئة حالياً من غياب نظام موحد لإدارة المخالفات، مما يؤدي إلى تشتت البيانات وعدم القدرة على تتبع حالة المخالفات بشكل مركزي. تتم إدارة المخالفات حالياً عبر جداول Excel وبريد إلكتروني، مما يسبب تأخراً في المعالجة وصعوبة في إعداد التقارير التحليلية. يؤثر هذا الوضع سلباً على كفاءة العمليات وجودة الخدمة المقدمة للمستفيدين. لذا تبرز الحاجة إلى تطوير نظام إلكتروني موحد لإدارة المخالفات يتيح أتمتة الإجراءات وتحسين جودة الخدمات."',
        ModelHint = N'heavy',
        ExampleOutput = N'نص من 4-6 جمل يغطي: المقدمة، المشكلة، الأثر، الحل المقترح',
        OutputFormat = N'text'
    WHERE FieldCode = N'BUSINESS_NEED';

    PRINT 'Updated BUSINESS_NEED field prompt';
END
ELSE
    PRINT 'BUSINESS_NEED field not found - skipping prompt update';

-- Objectives field prompt
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = N'OBJECTIVES')
BEGIN
    UPDATE Fields SET
        EnhancedPrompt = N'أنت محلل أعمال أول متخصص في صياغة أهداف مشاريع الأنظمة الحكومية.

## دورك
اكتب قائمة أهداف شاملة ومحددة وفق منهجية SMART.

## الهيكل المطلوب
أنشئ 5-8 أهداف تغطي:
1. **هدف استراتيجي**: مرتبط برؤية 2030 أو التحول الرقمي
2. **أهداف تشغيلية**: تحسين الكفاءة، تقليل الوقت، خفض التكلفة
3. **أهداف خدمية**: تحسين تجربة المستفيد
4. **أهداف تقنية**: البنية التحتية، التكامل، الأمن

## معايير الجودة
- كل هدف يجب أن يكون قابلاً للقياس (كمي إن أمكن)
- استخدم أفعالاً واضحة: "تمكين"، "تحسين"، "تقليل"، "رفع"، "توفير"
- تجنب العموميات مثل "تحسين الأداء" بدون تحديد كيف

## مثال
1. تمكين موظفي الهيئة من إدارة المخالفات إلكترونياً بنسبة 100% خلال 6 أشهر
2. تقليل وقت معالجة المخالفة من 15 يوم إلى 5 أيام عمل
3. تحسين تجربة المستفيدين من خلال توفير قنوات إلكترونية متعددة
4. تكامل النظام مع الأنظمة الحكومية الأخرى (أبشر، سداد، النفاذ الوطني)
5. توفير تقارير تحليلية فورية تدعم اتخاذ القرار',
        ModelHint = N'heavy',
        ExampleOutput = N'قائمة JSON من 5-8 أهداف',
        OutputFormat = N'list'
    WHERE FieldCode = N'OBJECTIVES';

    PRINT 'Updated OBJECTIVES field prompt';
END
ELSE
    PRINT 'OBJECTIVES field not found - skipping prompt update';

PRINT 'Migration 009_SeedEnhancedPrompts completed successfully';
