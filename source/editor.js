import {EditorState,StateField} from '@codemirror/state'
import {EditorView,Decoration,WidgetType,keymap,placeholder} from '@codemirror/view'
import {history,historyKeymap,defaultKeymap} from '@codemirror/commands'

class Bullet extends WidgetType {
  toDOM(){
    const el=document.createElement('span')
    el.textContent='•  '
    return el
  }
}
class Task extends WidgetType {
  constructor(done){super();this.done=done}
  eq(other){return other.done===this.done}
  toDOM(view){
    const box=document.createElement('input')
    box.type='checkbox'
    box.checked=this.done
    box.setAttribute('aria-label','完成任务')
    box.onchange=()=>{
      const from=view.state.doc.lineAt(view.posAtDOM(box)).from+3
      view.dispatch({changes:{from,to:from+1,insert:box.checked?'x':' '}})
    }
    return box
  }
}
function decorate(state){
  const ranges=[],cursor=state.selection.main
  for(let i=1;i<=state.doc.lines;i++){
    const {text,from,to}=state.doc.line(i)
    const editing=cursor.head>=from&&cursor.head<=to
    function prefix(n,widget){
      if(widget||!editing)ranges.push(Decoration.replace({widget}).range(from,from+n))
      else ranges.push(Decoration.mark({class:'syntax'}).range(from,from+n))
    }
    const style=name=>ranges.push(Decoration.line({class:name}).range(from))
    const h=text.match(/^(#{1,3}) /)
    if(h){style('heading h'+h[1].length);prefix(h[0].length)}
    else if(text.startsWith('> ')){style('quote');prefix(2)}
    else if(/^[-*] \[[ xX]\] /.test(text)){
      const done=text[3]!==' '
      prefix(6,new Task(done))
      if(done)style('finished')
    }
    else if(/^[-*] /.test(text)&&!editing)prefix(2,new Bullet())
    for(const m of text.matchAll(/\*\*([^*]+)\*\*|`([^`]+)`/g)){
      const a=from+m.index,b=a+m[0].length,n=m[1]?2:1
      const marks=cursor.head>=a&&cursor.head<=b?Decoration.mark({class:'syntax'}):Decoration.replace({})
      ranges.push(marks.range(a,a+n),Decoration.mark({class:m[1]?'bold':'inline'}).range(a+n,b-n),marks.range(b-n,b))
    }
  }
  return Decoration.set(ranges,true)
}
const markdown=StateField.define({
  create:decorate,
  update(value,tr){return tr.docChanged||tr.selection?decorate(tr.state):value},
  provide:f=>EditorView.decorations.from(f)
})
window.makeEditor=(parent,changed)=>{
  const extensions=[history(),keymap.of([...historyKeymap,...defaultKeymap]),markdown,EditorView.lineWrapping,
    placeholder('写点什么…'),EditorView.contentAttributes.of({'aria-label':'便签正文',spellcheck:'false'}),
    EditorView.domEventHandlers({drop:e=>{if(e.dataTransfer.files.length){e.preventDefault();return true}}}),
    EditorView.updateListener.of(u=>{if(u.docChanged)changed(u.state.doc.toString())})]
  const view=new EditorView({parent,extensions})
  return {view,load(doc){view.setState(EditorState.create({doc,extensions,selection:{anchor:doc.length}}));view.scrollDOM.scrollTop=0}}
}
