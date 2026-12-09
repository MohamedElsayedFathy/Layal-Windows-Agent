# محول WebRTC VAD المحلي

## النطاق

يضيف `WebRtcVadActivityDetector` محولًا اختياريًا للعقد `ISpeechActivityDetector` المستخدم بواسطة `SpeechDuplexFrameProcessor`.

- المدخل: mono PCM16، تردد 16 kHz، إطار واحد 10 ms (160 sample).
- الخوارزمية: WebRTC VAD التقليدي القائم على Gaussian Mixture Model (GMM)، وليس VAD عصبيًا.
- النتيجة: القرار ثنائي؛ قيمة `Probability` في العقد الحالي تصبح 1 أو 0 للتوافق فقط، وليست confidence معايرة.
- دورة الحياة: لا يفتح جهازًا ولا يسجل صوتًا؛ يستهلك إطار الذاكرة الذي يمرره المضيف، ويجب أن يستدعي المضيف `Dispose` عند إنهاء الجلسة.

## التفعيل

أضف المحول صراحةً إلى مستضيف معالجة الإطارات بعد اختيار AEC مناسب. لا يغير هذا PR مسار `LocalVoiceService` أو half-duplex الحالي ولا يفعّل التقاط الميكروفون بصورة مستمرة.

## التشغيل والتحقق

```powershell
dotnet test tests/Layal.Tests/Layal.Tests.csproj --configuration Release --filter FullyQualifiedName~WebRtcVadActivityDetectorTests
```

اختبارات الوحدة تتحقق من الصمت، صيغة الإطار، معدل العينة، وضع الشدة، والتخلص من المورد. لا تثبت دقة الكلام المصري أو الفصحى أو الإنجليزية في الضوضاء؛ القبول الميداني يحتاج التسجيلات المصرح بها ومصفوفة الميكروفون المستقلة.

## الحدود

- لا يحتوي على AEC ولا يزيل صدى TTS.
- لا يحقق Full-duplex وحده.
- لا يثبت زمن استجابة أو false accept/reject على أجهزة فعلية.
- لا يُستبدل كاشف الطاقة الحالي تلقائيًا.
