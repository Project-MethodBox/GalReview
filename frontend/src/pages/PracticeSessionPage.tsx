import { useEffect, useRef, useState } from 'react'
import { Link, useParams } from 'react-router'
import AppShell, { PageHeader } from '../components/AppShell'
import AnswerDiffView from '../components/AnswerDiffView'
import ClozePrompt from '../components/ClozePrompt'
import HintLadderPanel from '../components/HintLadderPanel'
import NoteReviewPanel from '../components/NoteReviewPanel'
import TeachingSessionPanel from '../components/TeachingSessionPanel'
import { api } from '../lib/api'
import { detectHesitation } from '../lib/hesitation'
import type { PracticeAnswer, PracticeSession, QuestionHelp } from '../types/api'

const kindLabels: Record<string, string> = {
  SINGLE_CHOICE: '单选题', FILL_BLANK: '填空题', TRUE_FALSE: '判断题',
  TERM_DEFINITION: '名词解释', ESSAY: '简答题', CLOZE: '挖空题',
}

export default function PracticeSessionPage() {
  const { sessionId = '' } = useParams(); const [session, setSession] = useState<PracticeSession | null>(null)
  const [index, setIndex] = useState(0); const [value, setValue] = useState(''); const [result, setResult] = useState<PracticeAnswer | null>(null)
  const [message, setMessage] = useState(''); const [busy, setBusy] = useState(false); const startedAt = useRef(performance.now())
  const [help, setHelp] = useState<QuestionHelp | null>(null)
  // 提示与改答都是「作答信号」的一部分（方案 §11.1 / §11.2）：提示不扣分，但会记进作答记录。
  const [hintsUsed, setHintsUsed] = useState(0)
  const [editCount, setEditCount] = useState(0)
  const editTimer = useRef<number | undefined>(undefined)
  useEffect(() => { void api.getPracticeSession(sessionId).then(setSession).catch((error: unknown) => setMessage(error instanceof Error ? error.message : '练习读取失败。')) }, [sessionId])
  const question = session?.questions[index]
  const resultLabel = result ? ({
    PERFECT: '完整掌握', CORRECT: '掌握良好', PARTIAL: '部分回忆',
    WRONG_RELATED: '需要再温习', NO_RECALL: '尚未回忆', ABSTAINED: '本题暂不计入安排',
  } as const)[result.outcome] : ''
  // 犹豫信号只看「作答过程」，不做诊断、不扣分。
  const hesitation = result ? detectHesitation({ elapsedMs: performance.now() - startedAt.current, editCount, hintsUsed }) : null

  // 一次「改答」= 一次停顿之后的再次修改：连续打字只算一次，改了又改才算多次改答。
  function updateValue(next: string) {
    setValue(next)
    window.clearTimeout(editTimer.current)
    editTimer.current = window.setTimeout(() => setEditCount((current) => current + 1), 1500)
  }

  async function submit(answerValue?: string) {
    if (!question) return; setBusy(true); setMessage('')
    try {
      const raw = answerValue ?? value
      const parts = question.kind === 'FILL_BLANK' || question.kind === 'CLOZE' ? raw.split('\n').filter(Boolean) : [raw]
      const answer = await api.savePracticeAnswer(sessionId, question.questionId, parts, Math.round(performance.now() - startedAt.current), 1, hintsUsed); setResult(answer)
    } catch (error) { setMessage(error instanceof Error ? error.message : '答案提交失败。') } finally { setBusy(false) }
  }
  async function next() {
    if (!session) return
    if (index + 1 < session.questions.length) { setIndex(index + 1); setValue(''); setResult(null); setHelp(null); setHintsUsed(0); setEditCount(0); startedAt.current = performance.now(); return }
    setBusy(true)
    try { const completed = await api.completePracticeSession(sessionId); setSession((current) => current ? { ...current, ...completed.session, questions: current.questions } : completed.session); setResult(null); setHelp(null) }
    catch (error) { setMessage(error instanceof Error ? error.message : '练习完成失败。') } finally { setBusy(false) }
  }
  async function requestHelp() {
    if (!question) return; setBusy(true); setMessage(''); try { setHelp(await api.getQuestionHelp(question.questionId, true)) } catch (error) { setMessage(error instanceof Error ? error.message : '帮助内容读取失败。') } finally { setBusy(false) }
  }

  const isCloze = question?.kind === 'CLOZE'
  return <AppShell><main className="page practice-session-page">
    <PageHeader title={session?.status === 'COMPLETED' ? '练习完成' : '日常练习'} description={session ? `${Math.min(index + 1, session.questions.length)} / ${session.questions.length}` : '正在读取题目'} actions={<Link className="button button--quiet" to={session ? `/projects/${session.projectId}` : '/projects'}>退出练习</Link>} />
    {message ? <p className="status-line status-line--error" role="alert">{message}</p> : null}
    {session?.status === 'COMPLETED' ? <section className="practice-complete workspace-card"><span className="section-label">结果</span><h2>本轮练习已经记录</h2><p>共作答 {session.answers.length} 道，其中 {session.answers.filter((item) => item.gradingStatus === 'DECIDED').length} 道形成复习记录，{session.answers.filter((item) => item.correct === true).length} 道完整掌握。{session.answers.some((item) => item.gradingStatus === 'ABSTAINED') ? `另有 ${session.answers.filter((item) => item.gradingStatus === 'ABSTAINED').length} 道未形成可靠判定，未影响掌握度与复习时间。` : ''}</p><Link className="button button--primary" to={`/projects/${session.projectId}`}>返回题库</Link></section> : question ? <section className="practice-question-card">
      <header><span>{kindLabels[question.kind] || question.kind.replaceAll('_', ' ')}</span><strong>{question.score} 分</strong></header>
      {isCloze
        ? <ClozePrompt prompt={question.prompt} value={value} onChange={updateValue} revealed={Boolean(result)} correctAnswers={result?.correctAnswers} />
        : <h2>{question.prompt}</h2>}
      {!result && question.kind === 'SINGLE_CHOICE' ? <div className="practice-options">{question.options.map((option) => <button key={option.id} disabled={busy} onClick={() => void submit(option.id)}><b>{option.id}</b><span>{option.text}</span></button>)}</div> : null}
      {!result && question.kind === 'TRUE_FALSE' ? <div className="practice-options practice-options--binary"><button disabled={busy} onClick={() => void submit('true')}>正确</button><button disabled={busy} onClick={() => void submit('false')}>错误</button></div> : null}
      {!result && question.kind !== 'SINGLE_CHOICE' && question.kind !== 'TRUE_FALSE' && !isCloze ? <div className="practice-written-answer"><textarea rows={question.kind === 'FILL_BLANK' ? 5 : 8} value={value} placeholder={question.kind === 'FILL_BLANK' ? '每个空的答案单独一行' : isCloze ? '' : '写下你的答案'} onChange={(event) => updateValue(event.target.value)} /><button className="button button--primary" disabled={busy || !value.trim()} onClick={() => void submit()}>{busy ? '正在判分' : '提交答案'}</button></div> : null}
      {!result && isCloze ? <div className="practice-written-answer"><button className="button button--primary" disabled={busy || !value.trim()} onClick={() => void submit()}>{busy ? '正在判分' : '提交答案'}</button></div> : null}
      {!result ? <HintLadderPanel sessionId={sessionId} questionId={question.questionId} disabled={busy} onHintCountChange={(count) => setHintsUsed(count)} /> : null}
      {result ? <div className={`practice-result ${result.gradingStatus === 'ABSTAINED' ? 'is-neutral' : result.correct ? 'is-correct' : 'is-wrong'}`}><strong>{resultLabel}</strong><span>{result.gradingStatus === 'ABSTAINED' ? '系统未形成足够可靠的判定，本题已自动略过，不改变掌握度或下一次复习时间。' : result.correct ? `本题获得 ${result.awardedScore ?? question.score} 分，并形成复习记录。` : '本题已形成复习记录，系统会据此安排后续温习。'}</span>
        {hesitation?.hesitant ? <p className="practice-result__advice" data-testid="hesitation-advice">{hesitation.advice}（{hesitation.reasons.join('、')}）</p> : null}
        <AnswerDiffView diff={result.diff} />
        {result.gradingStatus === 'DECIDED' && result.correct !== true ? <button className="button button--quiet" disabled={busy} onClick={() => void requestHelp()}>查看资料依据</button> : null}
        {help ? <div className="practice-help"><strong>资料依据</strong>{help.matches.map((item, matchIndex) => <blockquote key={`${item.excerpt}-${matchIndex}`}>{item.excerpt}</blockquote>)}{help.generatedExplanation ? <p>{help.generatedExplanation}</p> : null}{!help.grounded ? <p>当前题目没有可用的资料出处，系统不会自由补写答案。</p> : null}</div> : null}
        <NoteReviewPanel questionId={question.questionId} knowledgePointId={question.knowledgePointId} />
        <TeachingSessionPanel projectId={session?.projectId || ''} knowledgePointId={question.knowledgePointId} />
        <button className="button button--primary" disabled={busy} onClick={() => void next()}>{index + 1 < session.questions.length ? '下一题' : '完成练习'}</button></div> : null}
    </section> : <p className="empty-row">正在读取练习。</p>}
  </main></AppShell>
}
