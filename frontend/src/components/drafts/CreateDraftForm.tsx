import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { searchLabs } from '../../api/labs'
import type { LabSummary } from '../../api/labs'
import {
  DEFAULT_LAB_TYPE,
  LAB_TYPES,
  MAX_GOAL_LENGTH,
  MAX_TITLE_LENGTH,
} from './DraftTypes'
import type { CreateDraftData, LabType } from './DraftTypes'

type Props = {
  /** Vraća true kada je nacrt kreiran. Polja forme se brišu tek tada. */
  onCreate: (draft: CreateDraftData) => Promise<boolean>
  submitting?: boolean
  error?: string
  requiresLabId?: boolean
}

export default function CreateDraftForm({
  onCreate,
  submitting = false,
  error = '',
  requiresLabId = false,
}: Props) {
  const [title, setTitle] = useState('')
  const [goal, setGoal] = useState('')
  const [type, setType] = useState<LabType>(DEFAULT_LAB_TYPE)
  const [titleError, setTitleError] = useState(false)
  const [labs, setLabs] = useState<LabSummary[] | null>(null)
  const [labsTruncated, setLabsTruncated] = useState(false)
  const [labsLoading, setLabsLoading] = useState(false)
  const [labsError, setLabsError] = useState('')
  const [labQuery, setLabQuery] = useState('')
  const [labId, setLabId] = useState('')
  const [labSelectionError, setLabSelectionError] = useState(false)

  useEffect(() => {
    if (!requiresLabId) return

    let cancelled = false
    setLabsLoading(true)
    setLabsError('')
    const query = labQuery.trim()
    const timer = setTimeout(() => {
      void searchLabs(query, null).then(result => {
        if (cancelled) return
        setLabsLoading(false)
        if (result.kind === 'ok') {
          setLabs(result.items)
          setLabsTruncated(result.truncated)
          setLabId(current => current !== '' && !result.items.some(lab => lab.id === current) ? '' : current)
        } else {
          setLabs(null)
          setLabsError(result.kind === 'unauthenticated'
            ? 'Niste prijavljeni.'
            : result.kind === 'forbidden'
              ? 'Nemate pravo da vidite laboratorije.'
              : 'Spisak laboratorija trenutno nije moguće učitati.')
        }
      })
    }, query === '' ? 0 : 250)

    return () => {
      cancelled = true
      clearTimeout(timer)
    }
  }, [labQuery, requiresLabId])

  const selectedLab = labs?.find(lab => lab.id === labId) ?? null
  const activeLabId = selectedLab?.id ?? ''

  function resetForm() {
    setTitle('')
    setGoal('')
    setType(DEFAULT_LAB_TYPE)
    setLabId('')
    setLabQuery('')
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (submitting) return

    const cleanTitle = title.trim()

    if (cleanTitle.length === 0) {
      setTitleError(true)
      return
    }

    if (requiresLabId && !activeLabId) {
      setLabSelectionError(true)
      return
    }

    setTitleError(false)
    setLabSelectionError(false)

    const created = await onCreate({
      ...(requiresLabId ? { labId: activeLabId } : {}),
      title: cleanTitle,
      goal: goal.trim(),
      type,
    })

    if (created) resetForm()
  }

  const titleDescribedBy = titleError
    ? 'draft-title-hint draft-title-error'
    : 'draft-title-hint'

  return (
    // noValidate: validaciju radimo sami, da browser ne prikaže svoj balončić
    // umesto naše poruke (a server svakako validira ponovo).
    <form className="drafts-form" onSubmit={handleSubmit} noValidate>
      <h3>Novi nacrt zadatka</h3>

      <div className="drafts-field">
        <label htmlFor="draft-title">Naziv</label>

        <input
          id="draft-title"
          type="text"
          value={title}
          maxLength={MAX_TITLE_LENGTH}
          onChange={event => setTitle(event.target.value)}
          aria-invalid={titleError}
          aria-required="true"
          aria-describedby={titleDescribedBy}
        />

        <p id="draft-title-hint" className="hint">
          Obavezno, najviše {MAX_TITLE_LENGTH} karaktera.
          ({title.length}/{MAX_TITLE_LENGTH})
        </p>

        {titleError && (
          <p id="draft-title-error" className="error-text" role="alert">
            Unesite naziv nacrta.
          </p>
        )}
      </div>

      <div className="drafts-field">
        <label htmlFor="draft-goal">Cilj zadatka</label>

        <textarea
          id="draft-goal"
          value={goal}
          maxLength={MAX_GOAL_LENGTH}
          onChange={event => setGoal(event.target.value)}
          rows={4}
        />

        <p className="hint">
          Opciono, najviše {MAX_GOAL_LENGTH} karaktera.
        </p>
      </div>

      <div className="drafts-field">
        <label htmlFor="draft-type">Tip laboratorije</label>

        <select
          id="draft-type"
          value={type}
          onChange={event => setType(event.target.value as LabType)}
        >
          {LAB_TYPES.map(labType => (
            <option key={labType.value} value={labType.value}>
              {labType.label}
            </option>
          ))}
        </select>
      </div>

      {requiresLabId && (
        <div className="drafts-field">
          <label htmlFor="draft-lab-search">Pretraga laboratorija</label>
          <input
            id="draft-lab-search"
            type="search"
            value={labQuery}
            onChange={event => {
              setLabQuery(event.target.value)
              setLabSelectionError(false)
            }}
            placeholder="Unesite naziv laboratorije…"
            disabled={submitting}
          />

          <label htmlFor="draft-lab">Laboratorija</label>
          <select
            id="draft-lab"
            value={activeLabId}
            onChange={event => {
              setLabId(event.target.value)
              setLabSelectionError(false)
            }}
            disabled={labs == null || labsLoading || submitting}
            aria-required="true"
            aria-invalid={labSelectionError}
            aria-describedby={labSelectionError ? 'draft-lab-error' : undefined}
          >
            <option value="">Izaberite laboratoriju</option>
            {labs?.map(lab => <option key={lab.id} value={lab.id}>{lab.title}</option>)}
          </select>

          {labsLoading && !labsError && <p className="hint" role="status">Učitavanje laboratorija…</p>}
          {labsError && <p className="error-text" role="alert">{labsError}</p>}
          {!labsLoading && !labsError && labsTruncated && (
            <p className="hint" role="note">Prikazano je prvih 50 laboratorija. Pretražite da pronađete željenu laboratoriju.</p>
          )}
          {!labsLoading && !labsError && labs?.length === 0 && (
            <p className="hint">Nema laboratorija koje odgovaraju pretrazi.</p>
          )}
          {labSelectionError && (
            <p id="draft-lab-error" className="error-text" role="alert">Izaberite laboratoriju za nacrt.</p>
          )}
        </div>
      )}

      {error && (
        <p className="error-text" role="alert">
          {error}
        </p>
      )}

      <button
        type="submit"
        disabled={submitting || (requiresLabId && (!activeLabId || labsLoading || Boolean(labsError)))}
        aria-busy={submitting}
      >
        {submitting ? 'Kreiranje…' : 'Kreiraj nacrt'}
      </button>
    </form>
  )
}
