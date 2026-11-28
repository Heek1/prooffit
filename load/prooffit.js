// A load test of the whole comparison: upload a resume, save a vacancy, start the comparison
// and follow it until the report is ready, as a visitor's browser does.
//
//   docker compose -f docker-compose.yml -f load/compose.yml up -d --build
//   docker compose -f docker-compose.yml -f load/compose.yml run --rm k6
//
// It runs against the stack in Docker Compose with the keyword engine, so it measures the API,
// the queue and the database rather than a hosted model. Never point it at the public demo.

import http from 'k6/http'
import { check, fail, sleep } from 'k6'
import { Trend } from 'k6/metrics'

const BASE_URL = __ENV.BASE_URL || 'http://web'
// Comparisons started each second at the peak; half of it for the first plateau.
const PEAK = Number(__ENV.PEAK || 10)
const resume = open('../frontend/public/sample-resume.pdf', 'b')

// From request to finished report, waiting in the queue included.
const reportReady = new Trend('report_ready', true)

export const options = {
  scenarios: {
    // Visitors arrive at a steady rate, whether or not earlier comparisons have finished,
    // so a slow queue shows up as a growing wait rather than as fewer visitors.
    comparisons: {
      executor: 'ramping-arrival-rate',
      startRate: 1,
      timeUnit: '1s',
      preAllocatedVUs: 20,
      maxVUs: 300,
      stages: [
        { target: PEAK / 2, duration: '30s' },
        { target: PEAK / 2, duration: '1m' },
        { target: PEAK, duration: '30s' },
        { target: PEAK, duration: '1m' },
      ],
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{step:upload}': ['p(95)<1000'],
    'http_req_duration{step:vacancy}': ['p(95)<300'],
    'http_req_duration{step:start}': ['p(95)<300'],
    report_ready: ['p(95)<5000'],
  },
}

const VACANCY = `Requirements
- 2+ years of commercial experience with ASP.NET Core
- Entity Framework Core
- PostgreSQL and Redis
- React with TypeScript
- Docker and CI/CD pipelines
- English at B2 level or higher

Nice to have
- Kubernetes
- Kafka or RabbitMQ`

const json = { headers: { 'Content-Type': 'application/json' } }

export default function () {
  const upload = http.post(
    `${BASE_URL}/api/resumes`,
    { file: http.file(resume, 'resume.pdf', 'application/pdf') },
    { tags: { step: 'upload' } },
  )
  if (!check(upload, { 'resume stored': (r) => r.status === 201 })) fail(`upload: ${upload.status}`)

  // A vacancy seen before would be answered from the earlier report, so each one differs.
  const vacancy = http.post(
    `${BASE_URL}/api/vacancies`,
    JSON.stringify({ title: 'Load test', text: `${VACANCY}\n\nReference ${__VU}-${__ITER}-${Date.now()}` }),
    { ...json, tags: { step: 'vacancy' } },
  )
  if (!check(vacancy, { 'vacancy stored': (r) => r.status === 201 })) fail(`vacancy: ${vacancy.status}`)

  const started = Date.now()
  const analysis = http.post(
    `${BASE_URL}/api/analyses`,
    JSON.stringify({ resumeId: upload.json('id'), vacancyId: vacancy.json('id'), gitHubLogin: null }),
    { ...json, tags: { step: 'start' } },
  )
  if (!check(analysis, { 'comparison started': (r) => r.status === 202 })) fail(`start: ${analysis.status}`)

  // The page follows progress over server-sent events; polling reaches the same state.
  const id = analysis.json('id')
  for (let poll = 0; poll < 300; poll++) {
    const current = http.get(`${BASE_URL}/api/analyses/${id}`, { tags: { step: 'poll', name: 'GET /api/analyses/{id}' } })
    const status = current.json('status')
    if (status === 'completed' || status === 'failed') {
      reportReady.add(Date.now() - started)
      check(current, { 'report completed': () => status === 'completed' })
      return
    }
    sleep(0.1)
  }
  fail(`comparison ${id} did not finish in 30 seconds`)
}
