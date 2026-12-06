# مقارنة قياسات الأداء الميدانية

أضيفت أداة `tools/evaluation/compare_field_performance.py` لتجميع مخرجات `tools/Collect-LayalFieldPerformance.ps1` بعد إتمام جمع القياسات على الأجهزة الفعلية.

## الاستخدام

نفّذ على Windows بعد إنهاء ثلاثة التقاطات متكررة على الأقل لكل فئة جهاز، وبنفس سيناريو الحمل وإصدار Layal:

```powershell
python tools/evaluation/compare_field_performance.py `
  --capture low=artifacts/field-performance/low-01/performance-capture.json `
  --capture low=artifacts/field-performance/low-02/performance-capture.json `
  --capture low=artifacts/field-performance/low-03/performance-capture.json `
  --capture mid=artifacts/field-performance/mid-01/performance-capture.json `
  --capture mid=artifacts/field-performance/mid-02/performance-capture.json `
  --capture mid=artifacts/field-performance/mid-03/performance-capture.json `
  --capture high=artifacts/field-performance/high-01/performance-capture.json `
  --capture high=artifacts/field-performance/high-02/performance-capture.json `
  --capture high=artifacts/field-performance/high-03/performance-capture.json
```

تُكتب `field-performance-comparison.json` و`field-performance-comparison.csv` محليًا داخل `artifacts/field-performance/comparison`.

## ضمانات المقارنة

- يرفض التقاطًا غير مكتمل أو بإصدار schema غير معروف.
- يتطلب ثلاثة التقاطات أو أكثر لكل فئة: `low` و`mid` و`high`.
- يشترط تطابق اسم السيناريو وإصدار التطبيق بين كل الملفات.
- يطلب من المشغل تحديد الفئة صراحة؛ لا يستنتجها من RAM أو اسم المعالج.
- يجمع ملخص كل التقاط، ولا يدمج العينات الخام بين الأجهزة.
- لا ينسخ أسماء الأجهزة أو مسارات الملفات أو أسماء المستخدمين أو أي صوت/نص إلى تقرير المقارنة.
- لا يملأ GPU/VRAM أو الحرارة أو first-token latency أو WER/CER/MOS بقيم تقديرية؛ تظل هذه خارج نطاق الأداة.

## حدود القبول

نجاح اختبارات الأداة يثبت صحة التحقق والتجميع فقط. لا ينتج قياسات أداء فعلية. يلزم تشغيل الالتقاط على أجهزة Windows حقيقية low/mid/high وبثلاثة تكرارات على الأقل لكل فئة، مع سيناريوهات متطابقة وتوثيق إعداد الحمل.

## التحقق بعد تحديث الفرع

يجب أن يجري Windows Build وPowerShell acceptance وفحوص الأمن وسلسلة التوريد على رأس الفرع النهائي بعد إدخال خط أساس `main`، وليس على commit سابق له. لا تُسجل نتائج المقارنة الميدانية كـPASS قبل إرفاق captures حقيقية متطابقة السيناريو والإصدار.
