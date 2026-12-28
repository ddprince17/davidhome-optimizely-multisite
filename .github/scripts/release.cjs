const { readFileSync } = require('node:fs')

// Creation can race another successful run. Re-read the winner and verify its identity.
async function readOrCreate(read, create) {
  try {
    return (await read()).data
  } catch (error) {
    if (error.status !== 404) throw error
  }
  if (!create) return
  try {
    return (await create()).data
  } catch (error) {
    if (error.status !== 422) throw error
    return (await read()).data
  }
}

module.exports = async function release({ github, context, checkOnly = false }) {
  const tag = process.env.RELEASE_TAG
  if (!/^\d+\.\d+\.\d+$/.test(tag)) throw new Error(`Invalid GitVersion MajorMinorPatch: ${tag}`)

  const { repo, sha } = context
  const { git, repos } = github.rest
  const createTag = () => git.createRef({ ...repo, ref: `refs/tags/${tag}`, sha })
  const ref = await readOrCreate(
    () => git.getRef({ ...repo, ref: `tags/${tag}` }),
    checkOnly ? undefined : createTag
  )
  if (!ref) return

  let target = ref.object
  while (target.type === 'tag') {
    target = (await git.getTag({ ...repo, tag_sha: target.sha })).data.object
  }
  if (target.type !== 'commit' || target.sha !== sha) {
    throw new Error(`Tag ${tag} points to ${target.sha}. Expected tested commit ${sha}.`)
  }
  if (checkOnly) return

  const name = `Release ${tag}`
  const body = readFileSync('CHANGELOG', 'utf8')
  const release = await readOrCreate(
    () => repos.getReleaseByTag({ ...repo, tag }),
    () => repos.createRelease({ ...repo, tag_name: tag, target_commitish: sha, name, body })
  )
  if (release.draft || release.prerelease || release.name !== name ||
      release.body?.replaceAll('\r\n', '\n') !== body.replaceAll('\r\n', '\n')) {
    throw new Error(`Existing release ${tag} has different metadata. Review ${release.html_url}.`)
  }
  console.log(release.html_url)
}
