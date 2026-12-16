using TMPro;
using UnityEngine;

namespace Noddsay.Nodleihi.UI
{
    /// <summary>Passive view. Capacity/count/boost state are supplied by the race, never calculated in UI.</summary>
    public sealed class RaceComboView : MonoBehaviour
    {
        public RaceActionStyle style;
        public RaceActionGraphic ring;
        public TMP_Text valueLabel, caption;
        private int lastCount=-1,lastCapacity=-1;
        private bool lastMax;
        public void Present(int count,int capacity,bool maximum)
        {
            if (!style || !ring || !valueLabel) return;
            ring.Present(count,capacity,maximum);
            if(lastCount==count && lastCapacity==capacity && lastMax==maximum) return;
            lastCount=count; lastCapacity=capacity; lastMax=maximum;
            valueLabel.text=maximum ? style.maxValue : style.syncValue;
            valueLabel.fontSize=maximum ? 27 : 22;
            valueLabel.color=maximum ? style.ink : style.cream;
            if (caption) caption.gameObject.SetActive(false);
        }
    }
}
