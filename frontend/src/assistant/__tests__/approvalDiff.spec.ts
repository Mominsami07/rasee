import { describe, expect, it } from 'vitest'
import type { AssistantAction } from '../../services/assistantApi'
import { approvalDiffRows, diffableTaskId } from '../approvalDiff'

function makeAction(overrides: Partial<AssistantAction> = {}): AssistantAction {
  return {
    id: '22222222-2222-2222-2222-222222222222',
    conversationId: '11111111-1111-1111-1111-111111111111',
    messageId: '33333333-3333-3333-3333-333333333333',
    toolCallId: 'call_a',
    toolName: 'update_task',
    arguments: { id: 'aaaaaaaa-0000-0000-0000-000000000001', priority: 'high' },
    risk: 'requiresApproval',
    status: 'pendingApproval',
    result: null,
    errors: null,
    description: null,
    createdAtUtc: '2026-12-08T10:00:00Z',
    decidedAtUtc: null,
    ...overrides,
  }
}

const task = { id: 'aaaaaaaa-0000-0000-0000-000000000001', priority: 'medium', title: 'Buy milk' }

describe('diffableTaskId', () => {
  it('is the task id of a pending task update, and null otherwise', () => {
    expect(diffableTaskId(makeAction())).toBe('aaaaaaaa-0000-0000-0000-000000000001')
    expect(diffableTaskId(makeAction({ toolName: 'set_task_status' }))).toBe(
      'aaaaaaaa-0000-0000-0000-000000000001',
    )
    expect(diffableTaskId(makeAction({ toolName: 'delete_task' }))).toBeNull()
    expect(diffableTaskId(makeAction({ status: 'executed' }))).toBeNull()
    expect(diffableTaskId(makeAction({ arguments: { title: 'No id' } }))).toBeNull()
  })
})

describe('approvalDiffRows', () => {
  it('lists the new values only while the task is unknown (the id is never a row)', () => {
    expect(approvalDiffRows(makeAction(), null)).toEqual([
      { field: 'priority', oldValue: null, newValue: 'high' },
    ])
  })

  it('keeps only the changed fields once the task is known', () => {
    expect(
      approvalDiffRows(makeAction({ arguments: { id: 'x', priority: 'high', title: 'Buy milk' } }), task),
    ).toEqual([{ field: 'priority', oldValue: 'medium', newValue: 'high' }])
  })

  it('compares case-insensitively and shows a cleared field as none', () => {
    expect(approvalDiffRows(makeAction({ arguments: { id: 'x', priority: 'Medium' } }), task)).toEqual(
      [],
    )
    expect(
      approvalDiffRows(makeAction({ arguments: { id: 'x', title: null } }), task),
    ).toEqual([{ field: 'title', oldValue: 'Buy milk', newValue: 'none' }])
  })

  // Mandatory 4: null, undefined, "" and whitespace-only are the same empty value.
  it.each([
    ['null', null],
    ['undefined', undefined],
    ['an empty string', ''],
    ['whitespace', '   '],
  ])('does not list a field whose old value is %s and new value is empty', (_label, value) => {
    const emptyTask = { id: 'x', categoryId: value, description: value }
    expect(
      approvalDiffRows(makeAction({ arguments: { id: 'x', categoryId: '', description: undefined } }), emptyTask),
    ).toEqual([])
    // A cleared field is still a change when the old value was not empty.
    expect(approvalDiffRows(makeAction({ arguments: { id: 'x', title: value } }), task)).toEqual([
      { field: 'title', oldValue: 'Buy milk', newValue: 'none' },
    ])
  })

  // Mandatory 4: the label is "category", with the name from the store when it has it.
  it('labels categoryId as category and shows the category name from the store', () => {
    const names: Record<string, string> = { 'cat-1': 'Work', 'cat-2': 'Personal' }
    const lookup = { categoryName: (id: string) => names[id] ?? null }
    const withCategory = { ...task, categoryId: 'cat-1' }

    expect(
      approvalDiffRows(makeAction({ arguments: { id: 'x', categoryId: 'cat-2' } }), withCategory, lookup),
    ).toEqual([{ field: 'category', oldValue: 'Work', newValue: 'Personal' }])

    // An id the store does not know is "a category", never the raw id.
    expect(
      approvalDiffRows(makeAction({ arguments: { id: 'x', categoryId: 'cat-9' } }), withCategory, lookup),
    ).toEqual([{ field: 'category', oldValue: 'Work', newValue: 'a category' }])
    expect(
      approvalDiffRows(makeAction({ arguments: { id: 'x', categoryId: 'cat-9' } }), withCategory),
    ).toEqual([{ field: 'category', oldValue: 'a category', newValue: 'a category' }])
  })
})
