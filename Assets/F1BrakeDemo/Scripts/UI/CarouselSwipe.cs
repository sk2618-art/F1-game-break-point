using System;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 车款大图上的横向滑动：拖过 40px 就切一辆；滑动之后紧跟的那次 click 会被吞掉，
/// 避免"一划就自动开跑"。
/// </summary>
public class CarouselSwipe : MonoBehaviour, IBeginDragHandler, IEndDragHandler, IPointerClickHandler
{
    public Action<int> OnSwipe;   // dir: +1 下一辆 / -1 上一辆
    public Action OnClick;        // 点一下就开跑

    Vector2 _start;
    bool _dragging;
    bool _swiped;

    public void OnBeginDrag(PointerEventData e)
    {
        _start = e.position;
        _dragging = true;
        _swiped = false;
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (!_dragging) return;
        _dragging = false;
        float dx = e.position.x - _start.x;
        if (Mathf.Abs(dx) < 40f)
        {
            _swiped = false;
            return;
        }
        _swiped = true;
        Sfx.Tick();
        if (OnSwipe != null) OnSwipe(dx < 0f ? 1 : -1);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (_swiped) { _swiped = false; return; }   // 这一下是滑动的尾巴，不算点击
        if (OnClick != null) OnClick();
    }
}
