# مصفوفة قبول التكاملات الحية — 13 ديسمبر 2026

**الحالة:** خدمات المصدر موجودة بدرجات متفاوتة؛ لا يُعد وجود الخدمة اختبارًا لتكامل خارجي حي.

## 1. Microsoft Edge

- افتح ملف Edge المخصص وتحقق من العزل عن ملف المستخدم الشخصي.
- اختبر navigation وread page وsearch وpreview وclick وfill وupload وdownload.
- اختبر موافقة كل فعل، ثم الرفض وتأكد من عدم حدوث أثر.
- اختبر تبديل التبويب والصفحة والعنصر بعد الموافقة، والـ redirect والـ timeout والإلغاء.
- استخدم موقعًا تجريبيًا مملوكًا أو مصرحًا به، ولا تستخدم حسابًا أو بيانات فعلية حساسة.

## 2. REST/JSON

- اختبر HTTPS فقط للمضيفين البعيدين وloopback للتطوير المحلي.
- تحقق من المصادقة الصحيحة والخاطئة، timeout، حجم الاستجابة، redirect، method/path، والـ payload.
- اربط موافقة المستخدم ببصمة الاتصال والطلب المحدد.
- تحقق من أثر الطلب على endpoint تجريبي بعد الموافقة، وعدم حدوثه عند الرفض.

## 3. MCP

- استخدم خادم Streamable HTTP على loopback ومُعدًا يدويًا.
- اختبر initialize، اكتشاف tools، schema، tool result، timeout، cancel، disconnect، malformed response.
- اختبر عدم استدعاء أداة قبل الموافقة وبعد رفض المستخدم.
- سجل مصدر الخادم وهويته ونسخته، ولا تفترض أن اسم الأداة أو schema يثبت الأمان.

## 4. Windows UI Automation

- استخدم تطبيق WPF/Win32 تجريبيًا مملوكًا.
- اختبر InvokePattern لزر فريد، ValuePattern لحقل Edit غير محمي، وTogglePattern لCheckbox ثنائي.
- اختبر disabled/read-only/password/ambiguous/indeterminate ورفض الموافقة.
- أعد قراءة الحالة بعد الفعل، ولا تعتبر إرسال الأمر نجاحًا دون تحقق من postcondition.

## 5. Skills / Windows Sandbox

- اختبر حزمة مصرحًا بها داخل Windows Sandbox.
- تحقق من هوية الحزمة والناشر/التوقيع قبل التشغيل.
- اختبر عزل الملفات والشبكة والعمليات والذاكرة والوقت والإلغاء.
- تحقق من عدم بقاء عمليات أو ملفات أو اتصالات بعد انتهاء sandbox.
- لا تشغّل skill غير موثوقة أو حزمة عشوائية لمجرد اختبار المدخلات.

## 6. Gmail

- يتطلب OAuth Desktop Client حقيقيًا وحساب اختبار ومراجعة متطلبات Google/سياسة الخصوصية.
- تحقق أن scope يظل gmail.readonly وأن القراءة لا تغير الرسائل أو labels.
- اختبر disconnect أثناء refresh/reading، token rotation، expiration، attachments، errors.
- لا تودع client secrets أو refresh tokens أو رسائل حقيقية في المستودع.

## 7. التخزين

- اختبر migration من تنسيقات legacy، وbackup/restore، rollback، حساب مستخدم مختلف، وفشل جزئي.
- تحقق من أن DPAPI يحافظ على حدود المستخدم ولا يتم نسخ بيانات اعتماد بين الحسابات.
- لا تستخدم ملف البيانات الشخصي الحقيقي؛ استخدم Windows profile تجريبيًا.
- تحقق من أن export غير المشفر يحتاج موافقة وتحذيرًا صريحًا.

## 8. مخرجات القبول

كل جلسة يجب أن تحتوي على commit SHA، Windows build، إصدار Layal، إعداد الخدمة التجريبية، حالات PASS/FAIL/NOT TESTED، وصف الأثر الفعلي، سجل منقح، ومرجع artifact. لا تُعتمد الحالات التي لا تحتوي دليلًا أو التي لم تنفذ فعليًا.
