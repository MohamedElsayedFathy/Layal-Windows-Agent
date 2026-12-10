# محول NLMS التجريبي لإلغاء الصدى الصوتي

## النطاق

يضيف `ExperimentalNlmsEchoCanceller` تطبيقًا محليًا لخوارزمية Normalized Least Mean Squares (NLMS) على إطار mono PCM16 بطول 10 ms عند 16 kHz، وينفذ عقد `ISpeechEchoCanceller` الموجود في `SpeechDuplexFrameProcessor`.

## إعدادات المضيف

- يجب أن يرسل المضيف مرجع تشغيل TTS متزامنًا مع التقاط الميكروفون.
- يجب قياس/تقدير التأخير بين مسار العرض ومسار الالتقاط، ثم تمريره في `referenceDelaySamples`. القيمة الافتراضية صفر وليست افتراضًا صالحًا لكل بطاقة صوت.
- طول المرشح الافتراضي 1024 sample (64 ms)؛ يمكن تغييره ضمن حد 2048 sample.
- حماية double-talk الحالية heuristic تحفظية تعتمد نسبة RMS بين الميكروفون ومرجع العرض. ليست double-talk detector معيارية ولا يمكنها ضمان عدم تكيّف المرشح مع كلام المستخدم في كل غرفة أو جهاز.
- استدعاء `Reset` مطلوب عند تغيير مسار الصوت أو جهاز الإخراج/الإدخال أو تأخير المرجع. يجب التخلص من المزود عند إنهاء الجلسة.

## الحدود

هذا مزود تجريبي لا يُفعّل تلقائيًا ولا يفتح جهاز صوت. اختبارات الوحدة تولّد مسار echo رقميًا معروف التأخير لقياس تقارب NLMS وخفض الباقي؛ لا تثبت إلغاء الصدى عبر مكبرات صوت وغرف وميكروفونات فعلية. لا يحقق Full-duplex وحده ولا يستبدل قبول double-talk/ERLE/latency/CPU على عتاد حقيقي.

## تشغيل الاختبارات

```powershell
dotnet test tests/Layal.Tests/Layal.Tests.csproj --configuration Release --filter FullyQualifiedName~ExperimentalNlmsEchoCancellerTests
```
