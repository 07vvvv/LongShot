using System;
using System.Collections.Generic;
using System.Drawing;

namespace LongShot;

internal sealed class CaptureGuide : IDisposable
{
	private readonly List<CaptureGuideForm> _forms = new List<CaptureGuideForm>(4);

	internal int FormCountForTest => _forms.Count;

	internal CaptureGuide(
		Rectangle selectionOnScreen,
		int padding,
		int gap,
		int corner,
		int mark,
		float scale)
	{
		Rectangle top = new Rectangle(
			selectionOnScreen.Left - padding,
			selectionOnScreen.Top - padding,
			selectionOnScreen.Width + padding * 2,
			padding + corner);
		Rectangle bottom = new Rectangle(
			selectionOnScreen.Left - padding,
			selectionOnScreen.Bottom - corner,
			selectionOnScreen.Width + padding * 2,
			padding + corner);
		int sideTop = selectionOnScreen.Top - gap + corner;
		int sideHeight = Math.Max(1, selectionOnScreen.Height + gap * 2 - corner * 2);
		Rectangle left = new Rectangle(
			selectionOnScreen.Left - padding,
			sideTop,
			padding + corner,
			sideHeight);
		Rectangle right = new Rectangle(
			selectionOnScreen.Right - corner,
			sideTop,
			padding + corner,
			sideHeight);
		try
		{
			_forms.Add(new CaptureGuideForm(top, CaptureGuidePart.Top, padding, gap, corner, mark, scale));
			_forms.Add(new CaptureGuideForm(bottom, CaptureGuidePart.Bottom, padding, gap, corner, mark, scale));
			_forms.Add(new CaptureGuideForm(left, CaptureGuidePart.Left, padding, gap, corner, mark, scale));
			_forms.Add(new CaptureGuideForm(right, CaptureGuidePart.Right, padding, gap, corner, mark, scale));
		}
		catch
		{
			CloseFromOwner();
			throw;
		}
	}

	internal void Show()
	{
		foreach (CaptureGuideForm form in _forms)
		{
			form.Show();
		}
	}

	internal bool RenderForTest()
	{
		bool result = true;
		foreach (CaptureGuideForm form in _forms)
		{
			result &= form.RenderForTest();
		}
		return result;
	}

	internal void CloseFromOwner()
	{
		foreach (CaptureGuideForm form in _forms)
		{
			try
			{
				form.CloseFromOwner();
			}
			catch
			{
			}
			try
			{
				if (!form.IsDisposed && !form.Disposing)
				{
					form.Dispose();
				}
			}
			catch
			{
			}
		}
		_forms.Clear();
	}

	public void Dispose()
	{
		CloseFromOwner();
	}
}
