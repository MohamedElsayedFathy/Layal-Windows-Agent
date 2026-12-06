# تقارير ASR المنظمة لتقييم الصوت

تدعم أداة `tools/evaluation/score_speech_transcripts.py` الخيار `--json-output` لإخراج تقرير تجميعي منظم بجانب الجدول النصي الحالي.

## الاستخدام

```powershell
python tools/evaluation/score_speech_transcripts.py `
  --manifest path/to/speech-reference-set.json `
  --engine whisper_cpp_base `
  --check-audio-files `
  --json-output artifacts/speech/asr-metrics.json
```

## محتوى التقرير

يحتوي التقرير على عدد الحالات المقاسة وWER وCER لكل locale ومحرك، وأعداد الأخطاء والمراجع للكلمات والمحارف، وعدد الرموز الحرجة (النفي والأرقام) وأخطاءها، ومنهجية التطبيع والحساب.

لا ينسخ WAV أو transcript أو speakerId أو reviewerId أو المسارات المحلية. الحالات غير المسجلة أو التي لم يعتمد تفريغها بشريًا لا تدخل في الحساب. التقرير لا يقيس TTS MOS أو زمن البدء أو جودة الاستماع، ولا يضع أهداف جودة من تلقاء نفسه. اختيار عتبات إصدار لكل لهجة ومحرك يتطلب قرارًا موثقًا من مالك المنتج بعد ظهور بيانات فعلية.
