# LinkedIn post (draft)

*A short version of [the article](no-invented-evidence.uk.md), in English for LinkedIn.*

---

Ask a language model whether a resume meets a job's requirements and it will answer with
confidence. Sometimes from a line of the resume. Sometimes from "worked alongside a team that
used Kubernetes". Sometimes from nowhere.

I built ProofFit around one rule: the model proposes, plain code checks.

🔹 The resume is kept as numbered lines. For each requirement the model returns a status, the
lines it relies on, and the exact words it is quoting.
🔹 Code drops any line that does not exist, any quote that is not really in its line (whole
words: "Java" is not in "JavaScript"), and any GitHub fact the scanner never gathered.
🔹 A verdict left with no evidence becomes "no evidence". The model cannot talk a requirement
into the report as met.
🔹 Years of experience and the score are computed in code. The model is handed the numbers.
🔹 Hidden white text and "ignore previous instructions" lines prove nothing.

Measured on 35 hand-written cases with 196 labelled requirements: a keyword baseline gets
56.6%, gemini-3.5-flash 92.3%, with every one of its 144 cited lines among the right ones.

The honest part: the quote check removed nothing on these cases. Its job is to guarantee that
evidence exists. Whether the evidence is relevant (a real PostgreSQL line offered for Entity
Framework Core) still depends on the model and the prompt, and has to be measured separately.

And prompts have to be measured too: rules plus worked examples took gemini-3.5-flash-lite
from 67.9% to 83.0%, while the same longer prompt made a 1.5B local model worse.

Code, cases and results: https://github.com/Heek1/prooffit
Demo: https://prooffit.onrender.com

#LLM #AIEngineering #dotnet #Evaluation
