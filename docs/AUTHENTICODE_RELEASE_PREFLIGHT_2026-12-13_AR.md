# فحص ما قبل التوقيع الرقمي وإصدار Windows — 13 ديسمبر 2026

**الحالة الحالية:** NOT CONFIGURED / NOT VERIFIED.  
**هذا المستند لا ينشئ شهادة ولا يثبت وجود أسرار توقيع.**

## 1. المتطلبات قبل محاولة إصدار موقّع

- شهادة Code Signing موثوقة وسارية، مع سلسلة ثقة صالحة ووقت صلاحية مناسب.
- قرار موثق بشأن نوع الشهادة ومصدرها ومالكها.
- تخزين الأسرار في GitHub Actions Secrets فقط:
  - `LAYAL_SIGNING_CERTIFICATE_BASE64`
  - `LAYAL_SIGNING_CERTIFICATE_PASSWORD`
  - `LAYAL_SIGNING_CERTIFICATE_THUMBPRINT`
- لا تخزن الشهادة أو PFX أو المفتاح الخاص في Git أو artifacts عامة أو issues أو المحادثة.
- لا تضع أسرار التوقيع في workflow إلا في خطوة إصدار tag محمية بعد اجتياز release clearance.

## 2. بوابات التوقيع

1. تأكد أن tag الإصدار يشير إلى commit موجود في تاريخ `main`.
2. تأكد من نجاح Windows build وsecret scan وNuGet audit على commit ذاته.
3. أغلق `RELEASE_GATE_EVIDENCE.json` بأدلة Windows اليدوية المرتبطة بالـ commit المختبر.
4. أغلق رخصة المشروع وحقوق الأصول ومراجعة SBOM قبل نشر أي مخرجات.
5. شغّل `Build-LayalDistribution.ps1 -RequireCodeSigning` عبر المسار المحمي للـ tag.
6. تحقق من توقيع `Layal.exe` و`Layal.dll` والمثبت، ثم ختم RFC 3161.
7. شغّل `Verify-LayalDistributionIntegrity.ps1` و`validate_distribution.py --artifacts --require-signed`.
8. تحقق من SHA-256 لجميع المخرجات، ومن أن الناشر وسلسلة الثقة والتوقيت موثوقون على جهاز Windows نظيف.

## 3. حالات الفشل التي تمنع النشر

- شهادة غير صالحة أو غير موثوقة أو thumbprint لا يطابق.
- غياب timestamp أو فشل RFC 3161.
- ملف غير موقع أو توقيعه لا يطابق المتوقع.
- ملف يتغير بعد توقيعه/إنشاء manifest.
- release clearance قانوني أو قبول يدوي PENDING.
- أي تغيير في الملفات بعد ربط سجل الأدلة بالـ SHA المختبر.

## 4. الحالة الموثقة

تشغيل Windows build في 13 ديسمبر أنشأ حزمة CI غير موقعة وأكمل دورة المثبت التجريبية. خطوة إنشاء توزيع موقّع تخطيت لأن إصدار tag المعتمد وشهادة التوقيع وأدلة القبول ليست متاحة في هذا التشغيل. هذا سلوك حماية مقصود وليس فشلًا في البناء.

**لا تنشر الحزمة غير الموقعة على أنها إصدار رسمي.** حالة النشر العام تظل NO-GO حتى اجتياز جميع البوابات.
