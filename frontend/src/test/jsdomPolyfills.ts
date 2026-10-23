// jsdom has no AnimationEvent (without it React listens to vendor-prefixed animation events) and no scrollIntoView.
class AnimationEventPolyfill extends Event implements AnimationEvent {
  readonly animationName: string
  readonly elapsedTime: number
  readonly pseudoElement: string
  constructor(type: string, init: AnimationEventInit = {}) {
    super(type, init)
    this.animationName = init.animationName ?? ''
    this.elapsedTime = init.elapsedTime ?? 0
    this.pseudoElement = init.pseudoElement ?? ''
  }
}
window.AnimationEvent ??= AnimationEventPolyfill
Element.prototype.scrollIntoView ??= () => {}
