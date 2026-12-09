| Model | Prompt | Cases | Accuracy | Unsupported claims | Cited lines that show it | Tokens per case, in / out | Cost per 1,000 analyses | Median time per call |
|---|---|---|---|---|---|---|---|---|
| `gemini-3.5-flash` | minimal | 10 | 40 of 53 (75.5%) | 4 | 37 of 37 (100.0%) | 530 / 1,810 | $17.09 | 65.8 s |
| `gemini-3.5-flash` | rules | 8 of 10 so far | 36 of 42 (85.7%) | 1 | 30 of 31 (96.8%) | 730 / 1,926 | $18.43 | 18.1 s |
| `gemini-3.5-flash-lite` | minimal | 10 | 36 of 53 (67.9%) | 6 | 33 of 33 (100.0%) | 530 / 364 | $1.07 | 3.8 s |
| `gemini-3.5-flash-lite` | rules | 10 | 40 of 53 (75.5%) | 6 | 33 of 33 (100.0%) | 726 / 406 | $1.23 | 4.4 s |
| `gemini-3.5-flash-lite` | rules-examples | 10 | 44 of 53 (83.0%) | 2 | 33 of 33 (100.0%) | 876 / 341 | $1.11 | 9.2 s |
| `qwen2.5:1.5b` | minimal | 10 | 22 of 53 (41.5%) | 5 | 13 of 18 (72.2%) | 534 / 335 | $0, runs locally | 25.2 s |
| `qwen2.5:1.5b` | rules | 10, 2 with no usable answer | 9 of 53 (17.0%) | 7 | 4 of 6 (66.7%) | 727 / 187 | $0, runs locally | 11.8 s |
| `qwen2.5:1.5b` | rules-examples | 10, 3 with no usable answer | 11 of 53 (20.8%) | 1 | 2 of 3 (66.7%) | 894 / 119 | $0, runs locally | 6.8 s |
| `keyword` | none | 10 | 28 of 53 (52.8%) | 3 | 28 of 32 (87.5%) | none | none | none |

Costs use the paid tier's list prices per million tokens, from Google's Gemini Developer API pricing page (aistudio.google.com/docs/pricing), checked 2026-12-08; the free tier these runs used costs nothing. Thinking tokens count as output, as they are billed. An analysis here is one case: one resume against its requirements, in one call. A case the model gave no usable answer for counts every requirement as wrong; the app would fall back to keywords there.
