(()=>{
  if($('days').children.length!==7||!$('days').children[3].classList.contains('active'))return 'week'
  const view=editor.view
  if(!$('name').hidden||$('dateTitle').hidden||$('dateTitle').tabIndex>=0)return 'calendar heading'
  const insert=text=>view.dispatch({changes:{from:0,to:view.state.doc.length,insert:text}})
  insert('## test-text\n- [ ] task\n**bold**')
  if(!document.querySelector('.cm-line.heading'))return 'heading'
  document.querySelector('.cm-line input').click()
  if(!current.text.includes('[x]'))return 'task'
  $('days').children[6].click()
  if(current.text)return 'date'
  $('days').children[3].click()
  if(!current.text.includes('test-text'))return 'restore'
  function canEdit(){
    const r=$('view').getBoundingClientRect()
    const hit=document.elementFromPoint(r.left+5,r.top+8)
    return $('rail').classList.contains('wide')&&$('rail').getBoundingClientRect().right<=r.left&&
      r.width>240&&$('view').contains(hit)&&document.activeElement===view.contentDOM
  }
  main.style.width='470px'
  $('fold').click()
  $('days').children[3].click()
  if(!canEdit())return 'calendar rail overlap'
  $('add').click()
  if(!$('dateTitle').hidden||$('name').offsetHeight<38)return 'note heading'
  $('list').firstChild.click()
  if(!canEdit())return 'note rail overlap'
  insert('test-normal')
  if(current.text!=='test-normal')return 'edit with rail'
  $('help').click()
  if($('rail').classList.contains('wide')||$('guide').hidden)return 'guide layout'
  if($('view').getBoundingClientRect().right>$('guide').getBoundingClientRect().left)return 'guide overlap'
  $('fold').click()
  if(!$('guide').hidden)return 'rail layout'
  for(const width of [520,640,760]){
    main.style.width=width+'px'
    $('list').firstChild.click()
    if(!canEdit())return 'resize '+width
  }
  main.style.width=''
  $('del').click();$('ok').click()
  if(notes.length||!$('del').hidden)return 'delete'
  $('help').click()
  return !$('guide').hidden && JSON.parse(host.Load()).daily[key(date)].text===current.text
})()
