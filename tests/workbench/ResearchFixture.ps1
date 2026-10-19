# Synthetic metadata only. These pins identify no verified source/resource chain.
function New-ResearchFixturePin {
    $p=[DqixResearchStore+CodeReference]::new()
    $p.repository='dqix-synthetic-fixture/not-a-real-repository'; $p.commit='a'*40
    $p.region='USA'; $p.module='overlay_14'; $p.address='0x02100000'
    return $p
}
function New-ResearchFixtureStore {
    $s=[DqixResearchStore]::Create();$pin=New-ResearchFixturePin;$now='2026-10-19T00:00:00.0000000+00:00'
    $s.entities.Add([DqixResearchStore+Entity]@{id='asset:synthetic';type='asset';label='Synthetic fixture texture'})
    $s.entities.Add([DqixResearchStore+Entity]@{id='code:synthetic';type='code';label='Synthetic manual reference; not verified'})
    $s.relationships.Add([DqixResearchStore+Relationship]@{id='relationship:synthetic';from='asset:synthetic';to='code:synthetic';kind='reference';provenance='user-claim';uncertainty='hypothesis';sourcePin=$pin})
    $s.claims.Add([DqixResearchStore+Claim]@{id='claim:synthetic';entityId='asset:synthetic';author='Synthetic author';rationale='Explicit synthetic claim, no proof';createdAt=$now;updatedAt=$now;sourcePin=$pin})
    $s.proposals.Add([DqixResearchStore+FieldProposal]@{id='proposal:synthetic';entityId='asset:synthetic';parentType='Asset';proposedName='synthetic_purpose_name';rationale='Synthetic purpose hypothesis';author='Synthetic author';createdAt=$now;updatedAt=$now;referenceProvenance='user-claim';codeReference=$pin})
    return [DqixResearchStore]::FromJson([DqixResearchStore]::ExportJson($s))
}
